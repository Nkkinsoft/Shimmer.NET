using Android.Animation;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Views.Animations;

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
    private float _animatedRange = 1f;
    private Shader? _shader;

    // Borrowed from a ShimmerGroup; owned and disposed by the group, never by this drawable.
    private Shader? _sharedShader;
    private bool _usingSharedShader;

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
    private bool _reduceMotion = false;

    // Mirrors the Drawable's layout direction (pushed by the hosting widget) so Draw() can resolve
    // StartToEnd/EndToStart without a JNI call per frame.
    private bool _isRtl;

    // Tracks the alpha last set via the Drawable's own SetAlpha(int) contract (called by Android
    // and by ShimmerFrameLayout's Loading/Content cross-fade), independent of whatever Draw()
    // pulses _shimmerPaint.Alpha to internally when ReduceMotion is on.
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
    private int _lastPaintAlpha = -1;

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
        }
    } = true;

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

    /// <summary>
    /// Gets or sets the animation progress (0.0 to 1.0). Values above 1.0 represent the
    /// repeat-delay phase, during which nothing is drawn. Used for external synchronization
    /// (e.g. ShimmerGroup).
    /// </summary>
    public float Progress
    {
        get => field;
        set
        {
            field = float.IsFinite(value) ? Math.Max(value, 0f) : 0f;
            // Nothing is drawn while not loading (see ShimmerCompositing), so a group ticking a
            // content-state child at 60fps shouldn't force it to redraw.
            if (IsLoading) InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets or sets the base background color.
    /// </summary>
    public Color BaseColor
    {
        get => _baseColor;
        set { _baseColor = value; UpdateShader(); InvalidateSelf(); }
    }

    /// <summary>
    /// Gets or sets the shimmering highlight color.
    /// </summary>
    public Color HighlightColor
    {
        get => _highlightColor;
        set { _highlightColor = value; UpdateShader(); InvalidateSelf(); }
    }

    /// <summary>
    /// Gets or sets the angle of the shimmer in degrees.
    /// </summary>
    public float Angle
    {
        get => _angle;
        // Angle only affects the rotation matrix applied per-frame in Draw(), not the
        // gradient's color stops, so it doesn't need to rebuild the shader.
        set { _angle = value; InvalidateSelf(); }
    }

    /// <summary>
    /// Gets or sets the animation duration in milliseconds.
    /// </summary>
    public long Duration
    {
        get => _duration;
        set { _duration = Math.Max(1L, value); ResetAnimation(); }
    }

    /// <summary>
    /// Gets or sets the delay between animation repeats in milliseconds.
    /// </summary>
    public long RepeatDelay
    {
        get => _repeatDelay;
        set { _repeatDelay = Math.Max(0L, value); ResetAnimation(); }
    }

    /// <summary>
    /// Gets or sets the repeat count of the animation.
    /// </summary>
    public int RepeatCount
    {
        get => _repeatCount;
        set { _repeatCount = Math.Max(ValueAnimator.Infinite, value); ResetAnimation(); }
    }

    /// <summary>
    /// Gets or sets the repeat mode of the animation.
    /// </summary>
    public ValueAnimatorRepeatMode RepeatMode
    {
        get => (ValueAnimatorRepeatMode)_repeatMode;
        set
        {
            _repeatMode = value == ValueAnimatorRepeatMode.Reverse
                ? (int)ValueAnimatorRepeatMode.Reverse
                : (int)ValueAnimatorRepeatMode.Restart;
            ResetAnimation();
        }
    }

    /// <summary>
    /// Gets or sets the intensity (width) of the shimmer highlight (0.0 to 1.0).
    /// </summary>
    public float Intensity
    {
        get => _intensity;
        set { _intensity = ClampUnit(value, 0.3f); UpdateShader(); InvalidateSelf(); }
    }

    /// <summary>
    /// Gets or sets the dropoff (sharpness) of the shimmer highlight.
    /// </summary>
    public float Dropoff
    {
        get => _dropoff;
        set { _dropoff = ClampUnit(value, 0.5f); UpdateShader(); InvalidateSelf(); }
    }

    /// <summary>
    /// Gets or sets the shimmer direction.
    /// </summary>
    public ShimmerDirection Direction
    {
        get => _direction;
        set
        {
            _direction = Enum.IsDefined(value) ? value : ShimmerDirection.LeftToRight;
            InvalidateSelf();
        }
    }

    /// <summary>
    /// Gets the absolute direction the sweep actually runs in: <see cref="ShimmerDirection.StartToEnd"/>
    /// and <see cref="ShimmerDirection.EndToStart"/> resolved against the layout direction the
    /// hosting view pushed through <c>Drawable.SetLayoutDirection</c>.
    /// </summary>
    public ShimmerDirection ResolvedDirection => _direction switch
    {
        ShimmerDirection.StartToEnd => _isRtl ? ShimmerDirection.RightToLeft : ShimmerDirection.LeftToRight,
        ShimmerDirection.EndToStart => _isRtl ? ShimmerDirection.LeftToRight : ShimmerDirection.RightToLeft,
        _ => _direction
    };

    public override bool OnLayoutDirectionChanged(int layoutDirection)
    {
        bool isRtl = layoutDirection == (int)Android.Views.LayoutDirection.Rtl;
        if (isRtl == _isRtl) return false;
        _isRtl = isRtl;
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
            _shape = Enum.IsDefined(value) ? value : ShimmerShape.Linear;
            UpdateShader();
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
        set { _useMask = value; UpdateShader(); InvalidateSelf(); }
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
        set { _maskUsesBaseColor = value; UpdateShader(); InvalidateSelf(); }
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
        set { _reduceMotion = value; InvalidateSelf(); }
    }

    /// <summary>
    /// Gets or sets the animation interpolator.
    /// </summary>
    public IInterpolator Interpolator
    {
        get => field;
        set { field = value ?? throw new ArgumentNullException(nameof(value)); ResetAnimation(); }
    } = SharedLinearInterpolator;

    // Interpolators are stateless, so every drawable can share one instead of each allocating its
    // own Java object (a list of placeholders used to create one per row).
    private static readonly LinearInterpolator SharedLinearInterpolator = new();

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

    internal void SetSharedShader(Shader shader)
    {
        if (_usingSharedShader && ReferenceEquals(_sharedShader, shader)) return;

        _shader?.Dispose();
        _shader = null;
        _sharedShader = shader;
        _usingSharedShader = true;
        _shimmerPaint.SetShader(shader);
        InvalidateSelf();
    }

    internal void ClearSharedShader()
    {
        if (!_usingSharedShader) return;

        _usingSharedShader = false;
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
        float[] positions =
        [
            Math.Max((1f - intensity - dropoff) / 2f, 0f),
            0.5f,
            Math.Min((1f + intensity + dropoff) / 2f, 1f)
        ];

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
    /// Null color/direction/shape values leave the corresponding field unchanged.
    /// </summary>
    internal void ApplyInitialAttributes(
        Color? baseColor, Color? highlightColor,
        float angle, long duration, long repeatDelay, int repeatCount, ValueAnimatorRepeatMode repeatMode,
        float intensity, float dropoff,
        ShimmerDirection? direction, ShimmerShape? shape,
        bool useMask, bool maskUsesBaseColor, bool isLoading, bool autoStart, bool reduceMotion)
    {
        if (baseColor.HasValue) _baseColor = baseColor.Value;
        if (highlightColor.HasValue) _highlightColor = highlightColor.Value;
        _angle = angle;
        _duration = Math.Max(1L, duration);
        _repeatDelay = Math.Max(0L, repeatDelay);
        _repeatCount = Math.Max(ValueAnimator.Infinite, repeatCount);
        _repeatMode = repeatMode == ValueAnimatorRepeatMode.Reverse
            ? (int)ValueAnimatorRepeatMode.Reverse
            : (int)ValueAnimatorRepeatMode.Restart;
        _intensity = ClampUnit(intensity, 0.3f);
        _dropoff = ClampUnit(dropoff, 0.5f);
        if (direction.HasValue) _direction = Enum.IsDefined(direction.Value) ? direction.Value : ShimmerDirection.LeftToRight;
        if (shape.HasValue) _shape = Enum.IsDefined(shape.Value) ? shape.Value : ShimmerShape.Linear;
        _useMask = useMask;
        _maskUsesBaseColor = maskUsesBaseColor;
        _autoStart = autoStart;
        _reduceMotion = reduceMotion;

        UpdateShader();
        ResetAnimation();
        InvalidateSelf();

        if (isLoading) IsLoading = true;
    }

    public void Start()
    {
        if (IsExternallyDriven || !HostVisible) return;

        // Ensure animator exists even if Start is called before bounds/ResetAnimation runs
        if (_valueAnimator == null)
        {
            ResetAnimation();
        }

        if (_valueAnimator != null && !_valueAnimator.IsStarted)
        {
            _valueAnimator.Start();
            _animatorRunning = true;
        }
    }

    public void Stop()
    {
        _animatorRunning = false;
        if (_valueAnimator != null && _valueAnimator.IsStarted)
        {
            _valueAnimator.Cancel();
        }
    }

    public bool IsStarted => _valueAnimator?.IsStarted ?? false;

    private void ResetAnimation()
    {
        bool wasStarted = IsStarted;
        _animatorRunning = false;
        _valueAnimator?.Cancel();
        _valueAnimator?.RemoveAllUpdateListeners();
        _valueAnimator?.Dispose();

        // Handle repeat delay by extending the animator range beyond [0..1]
        // The Draw method will clamp values > 1 to provide a "waiting" effect.
        float totalValue = 1f + (float)_repeatDelay / Math.Max(_duration, 1);
        _animatedRange = totalValue;
        _valueAnimator = ValueAnimator.OfFloat(0f, totalValue);

        _valueAnimator!.SetDuration(_duration + _repeatDelay);
        _valueAnimator.RepeatCount = _repeatCount;
        _valueAnimator.RepeatMode = (ValueAnimatorRepeatMode)_repeatMode;
        _valueAnimator.SetInterpolator(Interpolator);
        _valueAnimator.AddUpdateListener(this);

        // Preserve the actual running state. In particular, changing a timing property while
        // a drawable is paused or detached must not silently restart its animator.
        if (wasStarted)
        {
            _valueAnimator.Start();
            _animatorRunning = true;
        }
    }

    private static float ClampUnit(float value, float fallback)
        => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : fallback;

    private void UpdateShader()
    {
        // Any shader-affecting change (or a bounds change) takes this drawable back to its own
        // shader; the owning group re-shares it if the sizes/appearance still match.
        _usingSharedShader = false;
        _sharedShader = null;

        Rect bounds = Bounds;
        if (bounds.IsEmpty) return;

        float width = bounds.Width();
        float height = bounds.Height();

        // Use transparent colors if masking, so only the highlight is visible
        int baseColor = _useMask && !_maskUsesBaseColor ? Color.Transparent.ToArgb() : _baseColor.ToArgb();
        int highlightColor = _highlightColor.ToArgb();

        _gradientColors[0] = baseColor;
        _gradientColors[1] = highlightColor;
        _gradientColors[2] = baseColor;

        _gradientPositions[0] = Math.Max((1f - _intensity - _dropoff) / 2f, 0f);
        _gradientPositions[1] = 0.5f;
        _gradientPositions[2] = Math.Min((1f + _intensity + _dropoff) / 2f, 1f);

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
        }
        if (_valueAnimator == null)
        {
            ResetAnimation();
        }
    }

    public override void Draw(Canvas canvas)
    {
        var activeShader = _usingSharedShader ? _sharedShader : _shader;
        if (activeShader == null || _width <= 0 || _height <= 0) return;

        // Priority: Externally set progress, then animator, then 0.
        float rawOffset = Progress;
        if (!IsExternallyDriven && _animatorRunning && _valueAnimator != null)
        {
            // AnimatedFraction * range equals AnimatedValue for a 0..range float animator, without
            // boxing a Java.Lang.Float on every frame.
            rawOffset = _valueAnimator.AnimatedFraction * _animatedRange;
        }

        // If rawOffset > 1, we are in the "repeat delay" phase
        if (rawOffset > 1f) return;

        float width = _width;
        float height = _height;

        if (_reduceMotion)
        {
            // Static pulse: keep the gradient centered (no sweep translation) and instead fade
            // the whole paint's alpha in and out via a triangle wave over the same progress
            // value, so the loading state stays legible without moving content on screen.
            float wave = 1f - Math.Abs(rawOffset * 2f - 1f);
            SetPaintAlpha((int)(_externalAlpha * (0.35f + 0.65f * wave)));

            _shaderMatrix.SetTranslate(_left, _top);
            activeShader.SetLocalMatrix(_shaderMatrix);
            canvas.DrawRect(_drawRect, _shimmerPaint);
            return;
        }

        SetPaintAlpha(_externalAlpha);

        float dx = 0, dy = 0;

        switch (ResolvedDirection)
        {
            case ShimmerDirection.LeftToRight:
                dx = width * (rawOffset * 2f - 1f);
                break;
            case ShimmerDirection.RightToLeft:
                dx = width * (1f - rawOffset * 2f);
                break;
            case ShimmerDirection.TopToBottom:
                dy = height * (rawOffset * 2f - 1f);
                break;
            case ShimmerDirection.BottomToTop:
                dy = height * (1f - rawOffset * 2f);
                break;
        }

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
        _externalAlpha = Math.Clamp(alpha, 0, 255);
        SetPaintAlpha(_externalAlpha);
        InvalidateSelf();
    }

    public override int Alpha => _externalAlpha;

    public override void SetColorFilter(ColorFilter? colorFilter)
    {
        _shimmerPaint.SetColorFilter(colorFilter);
        InvalidateSelf();
    }

    public override int Opacity => (int)Format.Translucent;

    public void OnAnimationUpdate(ValueAnimator animation)
    {
        InvalidateSelf();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            _valueAnimator?.RemoveUpdateListener(this);
            _valueAnimator?.Dispose();
            _shader?.Dispose();
            _shimmerPaint.Dispose();
            _shaderMatrix.Dispose();
            _drawRect.Dispose();
        }
        base.Dispose(disposing);
    }
}
