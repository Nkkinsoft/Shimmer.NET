using Android.Animation;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Views.Animations;
using Shimmer.NET.Helpers;

namespace Shimmer.NET.Drawables;

public enum ShimmerDirection
{
    LeftToRight = 0,
    RightToLeft = 1,
    TopToBottom = 2,
    BottomToTop = 3,
    /// <summary>Sweeps in reading direction: left to right in LTR layouts, right to left in RTL ones.</summary>
    StartToEnd = 4,
    /// <summary>Sweeps against reading direction: right to left in LTR layouts, left to right in RTL ones.</summary>
    EndToStart = 5
}

public enum ShimmerShape
{
    Linear = 0,
    Radial = 1
}

/// <summary>
/// A pure C# Shimmer Drawable that implements the shimmer animation.
/// Replacement for Java/Kotlin-based shimmer libraries.
/// </summary>
public class ShimmerDrawable : Drawable, ValueAnimator.IAnimatorUpdateListener
{
    private readonly Paint _shimmerPaint = new Paint();
    private readonly Rect _drawRect = new Rect();
    private readonly Matrix _shaderMatrix = new Matrix();

    // Reused across UpdateShader() calls to avoid allocating on every bounds/color/intensity change.
    private readonly int[] _gradientColors = new int[3];
    private readonly float[] _gradientPositions = new float[3];

    private ValueAnimator? _valueAnimator;
    private DrawableAnimatorListener? _animatorListener;
    private float _animatedRange = 1f;
    private Shader? _shader;

    // Borrowed from a ShimmerGroup; owned and disposed by the group, never by this drawable.
    private Shader? _sharedShader;
    private bool _usingSharedShader;
    private bool _sharedMatrixApplied;
    private float _sharedMatrixProgress = float.NaN;

    private Color _baseColor = Color.LightGray;
    private Color _highlightColor = Color.White;
    private float _angle = 20f;
    private long _duration = 1000L;
    private long _repeatDelay = 0L;
    private int _repeatCount = ValueAnimator.Infinite;
    private int _repeatMode = (int)ValueAnimatorRepeatMode.Restart;
    private float _intensity = 0.3f;
    private float _dropoff = 0.5f;
    private bool _useMask = false;
    private bool _maskUsesBaseColor = false;
    private bool _autoStart = true;
    private ShimmerDirection _direction = ShimmerDirection.LeftToRight;
    private ShimmerShape _shape = ShimmerShape.Linear;
    private ShimmerStyle _style = ShimmerStyle.Sweep;
    private bool _reduceMotion = false;

    // Mirrors the Drawable's layout direction (pushed by the hosting widget) so Draw() can resolve
    // StartToEnd/EndToStart without a JNI call per frame.
    private bool _isRtl;

    // Tracks the alpha last set via the Drawable's own SetAlpha(int) contract (called by Android
    // and by ShimmerFrameLayout's Loading/Content cross-fade), independent of whatever Draw()
    // pulses _shimmerPaint.Alpha to internally when ReduceMotion/Pulse/Wave is active.
    private int _externalAlpha = 255;

    // Per-frame state mirrored on the managed side so Draw() doesn't cross JNI for it every
    // frame (Rect.Width()/Height()/IsEmpty, ValueAnimator.IsStarted, Paint.Alpha).
    private float _width;
    private float _height;
    // Bounds origin: the gradient is built at (0,0), so Draw() translates it onto the bounds.
    // The bundled widgets always use (0,0,w,h), but a drawable hosted elsewhere may not.
    private float _left;
    private float _top;
    private bool _animatorRunning;
    // Infinite standalone delay animations sample their animator once per callback.
    // Draw can reuse that sample, and equal/delay-to-delay callbacks need no redraw.
    private float _sampledAnimatorProgress = float.NaN;
    private bool _isReversedIteration;
    private int _lastPaintAlpha = -1;
    private bool _disposed;

    internal float CachedWidth => _width;
    internal float CachedHeight => _height;
    internal bool HasZeroOrigin => _left == 0f && _top == 0f;
    internal bool IsDisposed => _disposed;

    /// <summary>
    /// Internal notification fired whenever an appearance or bounds-size property changes so an
    /// owning <see cref="Shimmer.NET.Widgets.ShimmerGroup"/> only re-evaluates shared shaders
    /// when something actually changed instead of polling every frame.
    /// </summary>
    internal event EventHandler? AppearanceChanged;

    /// <summary>
    /// Whether the view hosting this drawable can currently be seen (attached, shown, window
    /// focused). The bundled widgets keep this in sync; while false the animator never runs, so a
    /// placeholder hidden with <c>Visibility = Gone</c> but left in the Loading state costs
    /// nothing per frame. Defaults to true for drawables hosted outside the bundled widgets.
    /// </summary>
    public bool HostVisible
    {
        get => field;
        set
        {
            if (field == value) return;
            field = value;
            if (!field) Stop();
            else if (IsLoading && AutoStart) Start();
            HostVisibilityChanged?.Invoke(this, EventArgs.Empty);
        }
    } = true;

    internal event EventHandler? HostVisibilityChanged;
    internal bool IsClockParticipant => ShimmerMath.IsClockParticipant(IsLoading, HostVisible, _disposed);

    /// <summary>
    /// Gets or sets whether this shimmer is animated by an external clock (e.g., ShimmerGroup).
    /// If true, the internal animator is paused to save CPU.
    /// </summary>
    // Uses the C# 14 `field` keyword: the backing store only needs to be visible to this
    // accessor pair (Start()/Draw() read it back through the property itself), so there's no
    // need for a separate _isExternallyDriven field.
    public bool IsExternallyDriven
    {
        get => field;
        set
        {
            if (field != value)
            {
                field = value;
                if (field) Stop();
                else if (IsLoading && AutoStart) Start();
            }
        }
    }

    /// <summary>
    /// Gets the internal paint used for drawing the shimmer.
    /// Involved in masking logic.
    /// </summary>
    public Paint ShimmerPaint => _shimmerPaint;

    /// <summary>
    /// Gets or sets whether the animator starts as soon as it is (re)created (e.g. once bounds
    /// are known), independent of <see cref="IsLoading"/>. Backs <c>shimmer_auto_start</c>.
    /// </summary>
    public bool AutoStart
    {
        get => _autoStart;
        set
        {
            if (_autoStart == value) return;

            _autoStart = value;
            if (!_autoStart) Stop();
            else if (IsLoading) Start();
        }
    }

    private float _progress;

    /// <summary>
    /// Gets or sets the animation progress (0.0 to 1.0). Values above 1.0 represent the
    /// repeat-delay phase, during which nothing is drawn in overlay mode. Used for external
    /// synchronization (e.g. ShimmerGroup).
    /// </summary>
    public float Progress
    {
        get => _progress;
        set => SetProgressCore(value, fromSharedClock: false);
    }

    internal void SetSharedProgress(float progress)
        => SetProgressCore(progress, fromSharedClock: true);

    private void SetProgressCore(float value, bool fromSharedClock)
    {
        float previous = _progress;
        float next = float.IsFinite(value) ? Math.Max(value, 0f) : 0f;
        _progress = next;

        if (fromSharedClock)
        {
            if (_usingSharedShader && _sharedMatrixApplied)
            {
                _sharedMatrixProgress = next;
            }
        }
        else if (_sharedMatrixApplied)
        {
            // Direct writes to Progress may differ from the shared shader's last applied matrix.
            _sharedMatrixApplied = false;
            _sharedMatrixProgress = float.NaN;
        }

        // Keep the public progress even during delay, but don't redraw identical delay frames.
        // Appearance and alpha setters independently invalidate when their state changes.
        if (IsLoading && !_disposed && ShimmerMath.ProgressChangesPixels(previous, next))
            InvalidateSelf();
    }

    /// <summary>
    /// Gets or sets the base background color.
    /// </summary>
    public Color BaseColor
    {
        get => _baseColor;
        set
        {
            if (_baseColor == value) return;
            _baseColor = value;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the shimmering highlight color.
    /// </summary>
    public Color HighlightColor
    {
        get => _highlightColor;
        set
        {
            if (_highlightColor == value) return;
            _highlightColor = value;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Applies a curated <see cref="ShimmerPalette"/> in a single shader rebuild.
    /// </summary>
    public void ApplyPalette(ShimmerPalette palette, bool isDarkMode)
    {
        var (baseColor, highlightColor, _) = ShimmerTheme.GetPaletteColors(palette, isDarkMode);
        SetColors(baseColor, highlightColor);
    }

    internal void SetColors(Color baseColor, Color highlightColor)
    {
        if (_baseColor == baseColor && _highlightColor == highlightColor) return;
        _baseColor = baseColor;
        _highlightColor = highlightColor;
        UpdateShader();
        OnAppearanceChanged();
        InvalidateSelf();
    }

    /// <summary>
    /// Gets or sets the angle of the shimmer in degrees.
    /// </summary>
    public float Angle
    {
        get => _angle;
        // Angle only affects the rotation matrix applied per-frame in Draw(), not the
        // gradient's color stops, so it doesn't need to rebuild the shader unless detaching
        // from a group's shared shader whose matrix was built for another angle.
        set
        {
            float normalized = ShimmerMath.NormalizeAngle(value, 20f);
            if (_angle == normalized) return;
            _angle = normalized;
            if (_usingSharedShader) ClearSharedShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the animation duration in milliseconds.
    /// </summary>
    public long Duration
    {
        get => _duration;
        set
        {
            long normalized = ShimmerMath.NormalizeDuration(value);
            if (_duration == normalized) return;
            _duration = normalized;
            ResetAnimation();
        }
    }

    /// <summary>
    /// Gets or sets the delay between animation repeats in milliseconds.
    /// </summary>
    public long RepeatDelay
    {
        get => _repeatDelay;
        set
        {
            long normalized = ShimmerMath.NormalizeRepeatDelay(value);
            if (_repeatDelay == normalized) return;
            _repeatDelay = normalized;
            ResetAnimation();
        }
    }

    /// <summary>
    /// Gets or sets the repeat count of the animation.
    /// </summary>
    public int RepeatCount
    {
        get => _repeatCount;
        set
        {
            int normalized = ShimmerMath.NormalizeRepeatCount(value);
            if (_repeatCount == normalized) return;
            _repeatCount = normalized;
            ResetAnimation();
        }
    }

    /// <summary>
    /// Gets or sets the repeat mode of the animation.
    /// </summary>
    public ValueAnimatorRepeatMode RepeatMode
    {
        get => (ValueAnimatorRepeatMode)_repeatMode;
        set
        {
            int normalized = value == ValueAnimatorRepeatMode.Reverse
                ? (int)ValueAnimatorRepeatMode.Reverse
                : (int)ValueAnimatorRepeatMode.Restart;
            if (_repeatMode == normalized) return;
            _repeatMode = normalized;
            ResetAnimation();
        }
    }

    /// <summary>
    /// Gets or sets the intensity (width) of the shimmer highlight (0.0 to 1.0).
    /// </summary>
    public float Intensity
    {
        get => _intensity;
        set
        {
            float normalized = ShimmerMath.ClampUnit(value, 0.3f);
            if (_intensity == normalized) return;
            _intensity = normalized;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the dropoff (sharpness) of the shimmer highlight.
    /// </summary>
    public float Dropoff
    {
        get => _dropoff;
        set
        {
            float normalized = ShimmerMath.ClampUnit(value, 0.5f);
            if (_dropoff == normalized) return;
            _dropoff = normalized;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the shimmer direction.
    /// </summary>
    public ShimmerDirection Direction
    {
        get => _direction;
        set
        {
            var normalized = Enum.IsDefined(value) ? value : ShimmerDirection.LeftToRight;
            if (_direction == normalized) return;
            _direction = normalized;
            if (_usingSharedShader) ClearSharedShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets the absolute direction the sweep actually runs in: <see cref="ShimmerDirection.StartToEnd"/>
    /// and <see cref="ShimmerDirection.EndToStart"/> resolved against the layout direction the
    /// hosting view pushed through <c>Drawable.SetLayoutDirection</c>.
    /// </summary>
    public ShimmerDirection ResolvedDirection =>
        (ShimmerDirection)ShimmerMath.ResolveDirection((int)_direction, _isRtl);

    public override bool OnLayoutDirectionChanged(int layoutDirection)
    {
        bool isRtl = layoutDirection == (int)Android.Views.LayoutDirection.Rtl;
        if (isRtl == _isRtl) return false;
        _isRtl = isRtl;
        if (_usingSharedShader) ClearSharedShader();
        OnAppearanceChanged();
        InvalidateSelf();
        return true;
    }

    /// <summary>
    /// Gets or sets the shimmer shape.
    /// </summary>
    public ShimmerShape Shape
    {
        get => _shape;
        set
        {
            var normalized = Enum.IsDefined(value) ? value : ShimmerShape.Linear;
            if (_shape == normalized) return;
            _shape = normalized;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the visual animation style (<see cref="ShimmerStyle.Sweep"/>,
    /// <see cref="ShimmerStyle.Pulse"/>, or <see cref="ShimmerStyle.Wave"/>).
    /// When <see cref="ReduceMotion"/> is true, the drawable always renders as a static pulse.
    /// Draw-time only — does not rebuild the shader.
    /// </summary>
    public ShimmerStyle Style
    {
        get => _style;
        set
        {
            var normalized = Enum.IsDefined(value) ? value : ShimmerStyle.Sweep;
            if (_style == normalized) return;
            _style = normalized;
            if (_usingSharedShader) ClearSharedShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets whether the shimmer is in a masking mode.
    /// When true, the base color is omitted, allowing for content-aware masking.
    /// </summary>
    public bool UseMask
    {
        get => _useMask;
        set
        {
            if (_useMask == value) return;
            _useMask = value;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets whether mask mode keeps the base color instead of omitting it. With this on,
    /// masked content is repainted in the base/highlight colors (a classic skeleton look) and the
    /// area outside the content stays untouched. Only meaningful together with <see cref="UseMask"/>.
    /// Backs <c>shimmer_mask_uses_base_color</c>.
    /// </summary>
    public bool MaskUsesBaseColor
    {
        get => _maskUsesBaseColor;
        set
        {
            if (_maskUsesBaseColor == value) return;
            _maskUsesBaseColor = value;
            UpdateShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Updates both masking flags in a single shader rebuild (avoids building a throwaway shader
    /// when presets or AutoSkeleton enable both <see cref="UseMask"/> and <see cref="MaskUsesBaseColor"/>).
    /// </summary>
    internal void SetMaskOptions(bool useMask, bool maskUsesBaseColor)
    {
        if (_useMask == useMask && _maskUsesBaseColor == maskUsesBaseColor) return;
        _useMask = useMask;
        _maskUsesBaseColor = maskUsesBaseColor;
        UpdateShader();
        OnAppearanceChanged();
        InvalidateSelf();
    }

    /// <summary>
    /// Gets or sets whether to render as a static alpha pulse instead of a moving sweep, for
    /// users who have disabled system animations. Backs <c>shimmer_reduce_motion</c>; auto-detected
    /// from <c>Settings.Global.AnimatorDurationScale</c> by <see cref="Shimmer.NET.Widgets.ShimmerFrameLayout"/>
    /// unless explicitly overridden via XML. Draw-time only — doesn't require a shader rebuild.
    /// </summary>
    public bool ReduceMotion
    {
        get => _reduceMotion;
        set
        {
            if (_reduceMotion == value) return;
            _reduceMotion = value;
            if (_usingSharedShader) ClearSharedShader();
            OnAppearanceChanged();
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the animation interpolator.
    /// </summary>
    public IInterpolator Interpolator
    {
        get => field;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(field, value)) return;
            field = value;
            ResetAnimation();
        }
    } = SharedLinearInterpolator;

    // Interpolators are stateless, so every drawable can share one instead of each allocating its
    // own Java object (a list of placeholders used to create one per row).
    internal static readonly LinearInterpolator SharedLinearInterpolator = new();

    /// <summary>
    /// Gets or sets whether the shimmer is in a loading state.
    /// </summary>
    public bool IsLoading
    {
        get => field;
        set
        {
            if (field != value)
            {
                field = value;
                if (field && AutoStart) Start();
                else Stop();
                if (!_disposed) InvalidateSelf();
                LoadingStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>
    /// Raised after <see cref="IsLoading"/> changes. Used by <see cref="Shimmer.NET.Widgets.ShimmerGroup"/>
    /// to stop its shared clock when no child is loading.
    /// </summary>
    public event EventHandler? LoadingStateChanged;

    /// <summary>
    /// Gets whether this drawable is currently drawing with a shader shared by a
    /// <see cref="Shimmer.NET.Widgets.ShimmerGroup"/> instead of its own.
    /// </summary>
    public bool IsUsingSharedShader => _usingSharedShader;

    internal void SetSharedShader(Shader shader, bool matrixManagedExternally = false, float appliedProgress = float.NaN)
    {
        if (_disposed) return;

        if (_usingSharedShader && ReferenceEquals(_sharedShader, shader))
        {
            _sharedMatrixApplied = matrixManagedExternally;
            _sharedMatrixProgress = matrixManagedExternally ? appliedProgress : float.NaN;
            return;
        }

        _shader?.Dispose();
        _shader = null;
        _sharedShader = shader;
        _usingSharedShader = true;
        _sharedMatrixApplied = matrixManagedExternally;
        _sharedMatrixProgress = matrixManagedExternally ? appliedProgress : float.NaN;
        _shimmerPaint.SetShader(shader);
        InvalidateSelf();
    }

    internal void SetSharedMatrixApplied(bool applied)
    {
        _sharedMatrixApplied = applied;
        if (!applied) _sharedMatrixProgress = float.NaN;
    }

    /// <summary>
    /// Detaches from a group-owned shared shader without building a replacement shader. Used by
    /// <see cref="Shimmer.NET.Widgets.ShimmerGroup"/> before disposing an old shared shader or
    /// during teardown so children don't allocate throwaway Skia gradients.
    /// </summary>
    internal void DetachSharedShader()
    {
        if (!_usingSharedShader) return;

        _usingSharedShader = false;
        _sharedMatrixApplied = false;
        _sharedMatrixProgress = float.NaN;
        _sharedShader = null;
        if (!_disposed)
        {
            _shimmerPaint.SetShader(null);
        }
    }

    internal void ClearSharedShader()
    {
        if (_disposed) return;
        // A group replacing its shared shader first detaches every borrower. A child that
        // no longer matches is already marked unshared but still has no private shader.
        if (!_usingSharedShader && (_shader is not null || _width <= 0 || _height <= 0)) return;

        _usingSharedShader = false;
        _sharedMatrixApplied = false;
        _sharedMatrixProgress = float.NaN;
        _sharedShader = null;
        UpdateShader();
        InvalidateSelf();
    }

    internal static Shader BuildShader(
        Color baseColor, Color highlightColor, float intensity, float dropoff,
        ShimmerShape shape, bool useMask, bool maskUsesBaseColor, float width, float height)
    {
        int baseArgb = useMask && !maskUsesBaseColor ? Color.Transparent.ToArgb() : baseColor.ToArgb();
        int[] colors = [baseArgb, highlightColor.ToArgb(), baseArgb];
        var (start, center, end) = ShimmerMath.GradientStops(intensity, dropoff);
        float[] positions = [start, center, end];

        return shape == ShimmerShape.Linear
            ? new LinearGradient(0, 0, width, 0, colors, positions, Shader.TileMode.Clamp!)
            : new RadialGradient(width / 2f, height / 2f, Math.Max(width, height) / 2f, colors, positions, Shader.TileMode.Clamp!);
    }

    public ShimmerDrawable()
    {
        _shimmerPaint.AntiAlias = true;
    }

    // Lets the .NET-for-Android runtime re-create a managed peer for an existing Java instance
    // (e.g. a callback arriving for a drawable whose managed wrapper was collected). Without it
    // that path throws "Could not activate JNI Handle ... as managed type", the same crash the
    // widgets had before 1.3.1 added their constructors.
    protected ShimmerDrawable(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
        _shimmerPaint.AntiAlias = true;
    }

    /// <summary>
    /// Applies a full set of configuration values in one pass, performing at most a single
    /// shader rebuild and a single animator reset regardless of how many values are supplied.
    /// Used by <see cref="Shimmer.NET.Widgets.ShimmerFrameLayout"/> when applying XML attributes,
    /// so inflating a shimmer view doesn't tear down and recreate its ValueAnimator once per attribute
    /// (which matters when many shimmer placeholders are inflated at once, e.g. in a RecyclerView).
    /// Null color/direction/shape/style values leave the corresponding field unchanged.
    /// </summary>
    internal void ApplyInitialAttributes(
        Color? baseColor, Color? highlightColor,
        float angle, long duration, long repeatDelay, int repeatCount, ValueAnimatorRepeatMode repeatMode,
        float intensity, float dropoff,
        ShimmerDirection? direction, ShimmerShape? shape, ShimmerStyle? style,
        bool useMask, bool maskUsesBaseColor, bool isLoading, bool autoStart, bool reduceMotion)
    {
        if (baseColor.HasValue) _baseColor = baseColor.Value;
        if (highlightColor.HasValue) _highlightColor = highlightColor.Value;
        _angle = ShimmerMath.NormalizeAngle(angle, 20f);
        _duration = ShimmerMath.NormalizeDuration(duration);
        _repeatDelay = ShimmerMath.NormalizeRepeatDelay(repeatDelay);
        _repeatCount = ShimmerMath.NormalizeRepeatCount(repeatCount);
        _repeatMode = repeatMode == ValueAnimatorRepeatMode.Reverse
            ? (int)ValueAnimatorRepeatMode.Reverse
            : (int)ValueAnimatorRepeatMode.Restart;
        _intensity = ShimmerMath.ClampUnit(intensity, 0.3f);
        _dropoff = ShimmerMath.ClampUnit(dropoff, 0.5f);
        if (direction.HasValue) _direction = Enum.IsDefined(direction.Value) ? direction.Value : ShimmerDirection.LeftToRight;
        if (shape.HasValue) _shape = Enum.IsDefined(shape.Value) ? shape.Value : ShimmerShape.Linear;
        if (style.HasValue) _style = Enum.IsDefined(style.Value) ? style.Value : ShimmerStyle.Sweep;
        _useMask = useMask;
        _maskUsesBaseColor = maskUsesBaseColor;
        _autoStart = autoStart;
        _reduceMotion = reduceMotion;
        _animatedRange = ShimmerMath.ComputeAnimatedRange(_duration, _repeatDelay);

        UpdateShader();
        ResetAnimation(createIfMissing: false);
        InvalidateSelf();

        if (isLoading) IsLoading = true;
    }

    public void Start()
    {
        if (_disposed || IsExternallyDriven || !HostVisible) return;

        // Lazily create the animator on first Start() so externally-driven or idle drawables
        // never allocate a native ValueAnimator peer.
        if (_valueAnimator == null)
        {
            ResetAnimation(createIfMissing: true);
        }

        if (_valueAnimator != null && !_valueAnimator.IsStarted)
        {
            _isReversedIteration = false;
            _sampledAnimatorProgress = float.NaN;
            // Set before Start(): when system AnimatorDurationScale == 0 and RepeatCount >= 0,
            // Start() can invoke OnAnimationEnd synchronously, which clears _animatorRunning.
            _animatorRunning = true;
            _valueAnimator.Start();
        }
    }

    public void Stop()
    {
        _sampledAnimatorProgress = float.NaN;
        _animatorRunning = false;
        _isReversedIteration = false;
        if (!_disposed && _valueAnimator != null && _valueAnimator.IsStarted)
        {
            _valueAnimator.Cancel();
        }
    }

    public bool IsStarted => !_disposed && (_valueAnimator?.IsStarted ?? false);

    private void ResetAnimation(bool createIfMissing = false)
    {
        if (_disposed) return;

        float totalValue = ShimmerMath.ComputeAnimatedRange(_duration, _repeatDelay);
        _animatedRange = totalValue;

        if (_valueAnimator == null && !createIfMissing)
        {
            return;
        }

        bool wasStarted = IsStarted;
        _sampledAnimatorProgress = float.NaN;
        _animatorRunning = false;
        _isReversedIteration = false;

        if (_valueAnimator != null)
        {
            _valueAnimator.RemoveAllUpdateListeners();
            _valueAnimator.RemoveAllListeners();
            _valueAnimator.Cancel();
            _valueAnimator.Dispose();
            _valueAnimator = null;
        }

        _valueAnimator = ValueAnimator.OfFloat(0f, totalValue);
        _valueAnimator!.SetDuration(_duration + _repeatDelay);
        _valueAnimator.RepeatCount = _repeatCount;
        _valueAnimator.RepeatMode = (ValueAnimatorRepeatMode)_repeatMode;
        _valueAnimator.SetInterpolator(Interpolator);
        _valueAnimator.AddUpdateListener(this);
        _animatorListener ??= new DrawableAnimatorListener(this);
        _valueAnimator.AddListener(_animatorListener);

        // Preserve the actual running state. In particular, changing a timing property while
        // a drawable is paused or detached must not silently restart its animator.
        if (wasStarted && !IsExternallyDriven && HostVisible)
        {
            _animatorRunning = true;
            _valueAnimator.Start();
        }
    }

    private void OnAppearanceChanged()
    {
        if (!_disposed) AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateShader()
    {
        if (_disposed) return;

        // Any shader-affecting change (or a bounds change) takes this drawable back to its own
        // shader; the owning group re-shares it if the sizes/appearance still match.
        _usingSharedShader = false;
        _sharedMatrixApplied = false;
        _sharedMatrixProgress = float.NaN;
        _sharedShader = null;

        Rect bounds = Bounds;
        if (bounds.IsEmpty)
        {
            _shimmerPaint.SetShader(null);
            _shader?.Dispose();
            _shader = null;
            return;
        }

        float width = bounds.Width();
        float height = bounds.Height();

        // Use transparent colors if masking, so only the highlight is visible
        int baseColor = _useMask && !_maskUsesBaseColor ? Color.Transparent.ToArgb() : _baseColor.ToArgb();
        int highlightColor = _highlightColor.ToArgb();

        _gradientColors[0] = baseColor;
        _gradientColors[1] = highlightColor;
        _gradientColors[2] = baseColor;

        var (start, center, end) = ShimmerMath.GradientStops(_intensity, _dropoff);
        _gradientPositions[0] = start;
        _gradientPositions[1] = center;
        _gradientPositions[2] = end;

        Shader? oldShader = _shader;

        if (_shape == ShimmerShape.Linear)
        {
            _shader = new LinearGradient(
                0, 0, width, 0,
                _gradientColors, _gradientPositions,
                Shader.TileMode.Clamp!);
        }
        else
        {
            _shader = new RadialGradient(
                width / 2f, height / 2f, Math.Max(width, height) / 2f,
                _gradientColors, _gradientPositions,
                Shader.TileMode.Clamp!);
        }

        _shimmerPaint.SetShader(_shader);
        // The old shader (if any) is now unreferenced by the paint; dispose its native Skia
        // backing store instead of waiting on GC finalization.
        oldShader?.Dispose();
    }

    protected override void OnBoundsChange(Rect bounds)
    {
        base.OnBoundsChange(bounds);
        if (_disposed) return;

        _drawRect.Set(bounds);
        float width = bounds.Width();
        float height = bounds.Height();
        _left = bounds.Left;
        _top = bounds.Top;

        // The gradient only depends on the size, so a pure move keeps the current shader (and
        // a shader borrowed from a ShimmerGroup).
        bool sizeChanged = width != _width || height != _height;
        _width = width;
        _height = height;
        if (sizeChanged || (_shader == null && !_usingSharedShader))
        {
            UpdateShader();
            if (sizeChanged) OnAppearanceChanged();
        }
    }

    public override void Draw(Canvas canvas)
    {
        if (_disposed) return;

        var activeShader = _usingSharedShader ? _sharedShader : _shader;
        if (activeShader == null || _width <= 0 || _height <= 0) return;

        // Priority: Externally set progress, then animator, then 0.
        float rawOffset = _progress;
        if (!IsExternallyDriven && _animatorRunning && _valueAnimator != null)
        {
            // AnimatedFraction * range equals AnimatedValue for a 0..range float animator, without
            // boxing a Java.Lang.Float on every frame, while preserving symmetric repeat delays in
            // Reverse repeat mode.
            rawOffset = float.IsFinite(_sampledAnimatorProgress)
                ? _sampledAnimatorProgress
                : EffectiveAnimatorProgress(_valueAnimator);
        }

        // If rawOffset > 1, we are in the "repeat delay" phase.
        if (rawOffset > 1f)
        {
            if (!_useMask) return;

            // In mask mode, ShimmerCompositing already rendered the raw content into a SaveLayer
            // and expects a SrcIn pass; returning early would flash the unmasked raw content for
            // the whole delay. Fill with base color (skeleton) or transparent instead, preserving
            // both the base color's own alpha and any external cross-fade alpha.
            _shimmerPaint.SetShader(null);
            _shimmerPaint.Color = _maskUsesBaseColor ? _baseColor : Color.Transparent;
            _lastPaintAlpha = -1;
            SetPaintAlpha(_maskUsesBaseColor ? ShimmerMath.CompositeAlpha(_baseColor.A, _externalAlpha) : 0);
            canvas.DrawRect(_drawRect, _shimmerPaint);
            _shimmerPaint.SetShader(activeShader);
            return;
        }

        float width = _width;
        float height = _height;

        ShimmerStyle effectiveStyle = _reduceMotion ? ShimmerStyle.Pulse : _style;
        if (effectiveStyle != ShimmerStyle.Sweep)
        {
            // Static pulse / smooth wave: keep the gradient centered (no sweep translation) and
            // modulate the paint's alpha so the loading state breathes smoothly in place.
            int alpha = effectiveStyle == ShimmerStyle.Wave
                ? ShimmerMath.ComputeWaveAlpha(rawOffset, _externalAlpha)
                : ShimmerMath.ComputePulseAlpha(rawOffset, _externalAlpha);
            SetPaintAlpha(alpha);

            if (!ShimmerMath.ShouldReuseSharedMatrix(_usingSharedShader, _sharedMatrixApplied, HasZeroOrigin, rawOffset, _sharedMatrixProgress))
            {
                _shaderMatrix.SetTranslate(_left, _top);
                activeShader.SetLocalMatrix(_shaderMatrix);
            }
            canvas.DrawRect(_drawRect, _shimmerPaint);
            return;
        }

        SetPaintAlpha(_externalAlpha);

        if (!ShimmerMath.ShouldReuseSharedMatrix(_usingSharedShader, _sharedMatrixApplied, HasZeroOrigin, rawOffset, _sharedMatrixProgress))
        {
            var (dx, dy) = ShimmerMath.ComputeSweepOffset(rawOffset, width, height, (int)ResolvedDirection);

            // SetRotate/SetTranslate overwrite the whole matrix, so no Reset() is needed: one JNI
            // call fewer per frame for every visible shimmer.
            if (_shape == ShimmerShape.Linear)
            {
                _shaderMatrix.SetRotate(_angle, width / 2f, height / 2f);
                _shaderMatrix.PostTranslate(dx + _left, dy + _top);
            }
            else
            {
                _shaderMatrix.SetTranslate(dx + _left, dy + _top);
            }
            activeShader.SetLocalMatrix(_shaderMatrix);
        }

        canvas.DrawRect(_drawRect, _shimmerPaint);
    }

    private void SetPaintAlpha(int alpha)
    {
        if (alpha == _lastPaintAlpha) return;
        _lastPaintAlpha = alpha;
        _shimmerPaint.Alpha = alpha;
    }

    public override void SetAlpha(int alpha)
    {
        int clamped = ShimmerMath.ClampAlpha(alpha);
        if (_externalAlpha == clamped && _lastPaintAlpha == clamped) return;
        _externalAlpha = clamped;
        if (!_disposed)
        {
            SetPaintAlpha(_externalAlpha);
            InvalidateSelf();
        }
    }

    public override int Alpha => _externalAlpha;

    public override void SetColorFilter(ColorFilter? colorFilter)
    {
        if (_disposed) return;
        _shimmerPaint.SetColorFilter(colorFilter);
        InvalidateSelf();
    }

    public override int Opacity => (int)Format.Translucent;

    private float EffectiveAnimatorProgress(ValueAnimator animator) => ShimmerMath.ComputeEffectiveProgress(
        animator.AnimatedFraction, _animatedRange,
        _repeatMode == (int)ValueAnimatorRepeatMode.Reverse, _isReversedIteration);

    public void OnAnimationUpdate(ValueAnimator animation)
    {
        if (_disposed) return;
        // Keep the ordinary zero-delay path (and finite completion behavior) unchanged.
        // Do not suppress invalidations from a caller's unrelated animator.
        if (!ShimmerMath.CanReuseStandaloneDelay(_repeatDelay, _repeatCount, IsExternallyDriven,
                ReferenceEquals(animation, _valueAnimator)))
        {
            _sampledAnimatorProgress = float.NaN;
            InvalidateSelf();
            return;
        }
        float previous = _sampledAnimatorProgress;
        _sampledAnimatorProgress = EffectiveAnimatorProgress(animation);
        if (ShimmerMath.ProgressChangesPixels(previous, _sampledAnimatorProgress))
            InvalidateSelf();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _animatorRunning = false;
            _isReversedIteration = false;
            // A host may be disposed before its parent's removal callback. Wake the shared
            // clock's activity check while subscriptions still exist so it can become idle.
            HostVisibilityChanged?.Invoke(this, EventArgs.Empty);
            LoadingStateChanged = null;
            HostVisibilityChanged = null;
            AppearanceChanged = null;

            if (_valueAnimator != null)
            {
                _valueAnimator.RemoveAllUpdateListeners();
                _valueAnimator.RemoveAllListeners();
                if (_valueAnimator.IsStarted) _valueAnimator.Cancel();
                _valueAnimator.Dispose();
                _valueAnimator = null;
            }

            _animatorListener?.Dispose();
            _animatorListener = null;

            _usingSharedShader = false;
            _sharedMatrixApplied = false;
            _sharedMatrixProgress = float.NaN;
            _sharedShader = null;

            _shimmerPaint.SetShader(null);
            _shader?.Dispose();
            _shader = null;
            _shimmerPaint.Dispose();
            _shaderMatrix.Dispose();
            _drawRect.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class DrawableAnimatorListener : AnimatorListenerAdapter
    {
        private readonly WeakReference<ShimmerDrawable>? _owner;

        public DrawableAnimatorListener(ShimmerDrawable owner)
        {
            _owner = new WeakReference<ShimmerDrawable>(owner);
        }

        private DrawableAnimatorListener(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        public override void OnAnimationStart(Animator? animation)
        {
            if (_owner != null && _owner.TryGetTarget(out var owner) && !owner._disposed)
            {
                owner._isReversedIteration = false;
                owner._sampledAnimatorProgress = float.NaN;
            }
        }

        public override void OnAnimationRepeat(Animator? animation)
        {
            if (_owner != null && _owner.TryGetTarget(out var owner) && !owner._disposed
                && owner._repeatMode == (int)ValueAnimatorRepeatMode.Reverse)
            {
                owner._isReversedIteration = !owner._isReversedIteration;
            }
        }

        public override void OnAnimationEnd(Animator? animation)
        {
            if (_owner != null && _owner.TryGetTarget(out var owner) && !owner._disposed)
            {
                owner._animatorRunning = false;
                owner._isReversedIteration = false;
                owner._sampledAnimatorProgress = float.NaN;
            }
        }
    }
}
