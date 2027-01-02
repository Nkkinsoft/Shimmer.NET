using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Views.Animations;
using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;

namespace Shimmer.NET.Widgets;

/// <summary>
/// A container (LinearLayout) that synchronizes the shimmer animation for all nested shimmer
/// widgets (<see cref="ShimmerFrameLayout"/>, <see cref="ShimmerTextView"/>, and
/// <see cref="ShimmerImageView"/>). This ensures a perfectly unified "sweep" across several
/// independent views.
/// </summary>
[Register("shimmer.net.widgets.ShimmerGroup")]
public class ShimmerGroup : LinearLayout, ValueAnimator.IAnimatorUpdateListener
{
    private readonly Matrix _sharedMatrix = new();
    private ValueAnimator? _valueAnimator;
    private long _duration = 1000L;
    private long _repeatDelay = 0L;
    private long _staggerDelay = 0L;
    private bool _isStarted = false;
    private bool _userStopped = false;
    private float _animatedRange = 1f;
    private float _lastProgress = 0f;
    private bool _disposed;

    // Flattened cache of descendant shimmer hosts, rebuilt lazily whenever the view
    // hierarchy changes, so each animation tick just iterates a flat list instead of
    // re-walking the whole ViewGroup tree every ~16ms.
    private readonly List<IShimmerHost> _trackedChildren = new();
    private bool _childrenDirty = true;

    // Scratch set reused by RebuildChildCache (which runs on every layout pass) so diffing the
    // old and new child lists is O(n) and allocation-free instead of O(n^2) List.Contains calls.
    private readonly HashSet<IShimmerHost> _childSet = new();

    // The clock only runs while attached, window-focused, and at least one child is loading.
    private bool _hasActiveChildren = false;
    private bool _hasWindowFocus = true;

    private bool _useSharedShader = false;
    private bool _sharedShaderDirty = true;
    private bool _sharedMatrixIsIdentity = false;
    private Shader? _sharedShader;
    private Appearance _sharedAppearance;
    private int _sharedWidth;
    private int _sharedHeight;

    public ShimmerGroup(Context context) : base(context) { Init(null, 0); }
    public ShimmerGroup(Context context, IAttributeSet attrs) : base(context, attrs) { Init(attrs, 0); }
    public ShimmerGroup(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr) { Init(attrs, defStyleAttr); }

    // Required so the .NET-for-Android runtime can activate a managed peer for an existing
    // Java-side instance (e.g. XML layout inflation calls the Java constructor directly, which
    // then needs to marshal back to this managed type via this constructor). Without it,
    // inflation fails with "Could not activate JNI Handle ... as managed type".
    protected ShimmerGroup(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    private void Init(IAttributeSet? attrs, int defStyleAttr)
    {
        // Fields are set directly so the animator is built lazily once needed, not once per attribute.
        var cfg = ShimmerAttributeReader.ReadGroup(Context!, attrs, defStyleAttr);
        _duration = ShimmerMath.NormalizeDuration(cfg.Duration);
        _repeatDelay = ShimmerMath.NormalizeRepeatDelay(cfg.RepeatDelay);
        _staggerDelay = ShimmerMath.NormalizeRepeatDelay(cfg.StaggerDelay);
        _useSharedShader = cfg.UseSharedShader;
        _animatedRange = ShimmerMath.ComputeAnimatedRange(_duration, _repeatDelay);
    }

    /// <summary>
    /// Gets or sets the shared sweep duration in milliseconds.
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
    /// Gets or sets the pause between shared sweeps in milliseconds.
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
    /// Gets or sets the interpolator used by the shared clock. Defaults to a linear interpolator
    /// to match standalone <see cref="ShimmerDrawable"/> sweeps.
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
    } = ShimmerDrawable.SharedLinearInterpolator;

    /// <summary>
    /// Gets or sets a per-child phase offset in milliseconds for a cascading sweep: the n-th
    /// tracked shimmer (in layout order, nested ones included) runs <c>n * StaggerDelay</c> ms
    /// behind the first, so a list of rows ripples top to bottom instead of flashing at once.
    /// 0 (the default) keeps every child perfectly in sync. Staggered children each need their
    /// own shader matrix, so <see cref="UseSharedShader"/> has no effect while this is above 0.
    /// </summary>
    public long StaggerDelay
    {
        get => _staggerDelay;
        set
        {
            long stagger = ShimmerMath.NormalizeRepeatDelay(value);
            if (_staggerDelay == stagger) return;
            _staggerDelay = stagger;
            if (!_useSharedShader) return;
            if (stagger > 0) ReleaseSharedShader();
            else
            {
                _sharedShaderDirty = true;
                SyncSharedShader();
            }
        }
    }

    /// <summary>
    /// Gets or sets whether children with identical size and appearance share one gradient
    /// shader built by this group instead of each allocating its own. Children that differ
    /// (size, colors, intensity, dropoff, shape, style, mask, angle, direction, reduce-motion) keep their own shader.
    /// </summary>
    public bool UseSharedShader
    {
        get => _useSharedShader;
        set
        {
            if (_useSharedShader == value) return;
            _useSharedShader = value;
            if (value)
            {
                _sharedShaderDirty = true;
                SyncSharedShader();
            }
            else
            {
                ReleaseSharedShader();
            }
        }
    }

    /// <summary>
    /// Gets whether the shared clock is currently ticking (attached, window-focused, and at
    /// least one child loading).
    /// </summary>
    public bool IsClockRunning => !_disposed && _valueAnimator?.IsStarted == true;

    /// <summary>
    /// Applies a curated <see cref="ShimmerPalette"/> adapted to the current light or dark theme
    /// to every tracked descendant shimmer widget in this group.
    /// </summary>
    public void ApplyPalette(ShimmerPalette palette)
    {
        var context = Context;
        if (context == null || _disposed) return;
        if (_childrenDirty) RebuildChildCache();

        bool isDark = ShimmerTheme.IsDarkMode(context);
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var host = _trackedChildren[i];
            if (!host.IsHostDisposed)
                host.ShimmerDrawable.ApplyPalette(palette, isDark);
        }

        if (_useSharedShader && _staggerDelay == 0)
        {
            _sharedShaderDirty = true;
            SyncSharedShader();
        }
    }

    /// <summary>
    /// Applies Material 3 surface container colors (<c>colorSurfaceContainer</c> /
    /// <c>colorSurfaceContainerHighest</c>) from the host theme to every tracked descendant
    /// shimmer widget in this group.
    /// </summary>
    public bool ApplyMaterial3Colors()
    {
        var context = Context;
        if (context == null || _disposed) return false;
        if (!ShimmerTheme.TryResolveMaterial3Colors(context, out var baseColor, out var highlightColor))
            return false;

        if (_childrenDirty) RebuildChildCache();
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var host = _trackedChildren[i];
            if (!host.IsHostDisposed)
                host.ShimmerDrawable.SetColors(baseColor, highlightColor);
        }

        if (_useSharedShader && _staggerDelay == 0)
        {
            _sharedShaderDirty = true;
            SyncSharedShader();
        }
        return true;
    }

    public void Start()
    {
        if (_disposed) return;
        _userStopped = false;
        _isStarted = true;
        UpdateAnimatorRunningState();
    }

    public void Stop()
    {
        _userStopped = true;
        _isStarted = false;
        UpdateAnimatorRunningState();
    }

    private void UpdateAnimatorRunningState()
    {
        if (_disposed) return;

        // IsShown: a hidden group (Gone itself or under a Gone ancestor) has nothing to sweep.
        bool shouldRun = _isStarted && _hasActiveChildren && _hasWindowFocus && IsShown;
        if (shouldRun)
        {
            if (_valueAnimator == null)
            {
                ResetAnimation(createIfMissing: true);
            }
            if (_valueAnimator != null && !_valueAnimator.IsStarted)
            {
                _valueAnimator.Start();
            }
        }
        else if (_valueAnimator != null && _valueAnimator.IsStarted)
        {
            _valueAnimator.Cancel();
        }
    }

    private void EvaluateActivity()
    {
        if (_disposed) return;

        bool anyLoading = false;
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var host = _trackedChildren[i];
            if (!host.IsHostDisposed && host.ShimmerDrawable.IsClockParticipant)
            {
                anyLoading = true;
                break;
            }
        }

        _hasActiveChildren = anyLoading;
        UpdateAnimatorRunningState();
    }

    private void RefreshChildren()
    {
        if (_disposed) return;
        if (_childrenDirty) RebuildChildCache();
        EvaluateActivity();
    }

    private void OnChildActivityChanged(object? sender, EventArgs e)
    {
        _sharedShaderDirty = true;
        EvaluateActivity();
    }

    private void OnChildAppearanceChanged(object? sender, EventArgs e)
    {
        _sharedShaderDirty = true;
        if (!IsClockRunning && _useSharedShader && _staggerDelay == 0)
        {
            SyncSharedShader();
        }
    }

    private void ResetAnimation(bool createIfMissing = false)
    {
        if (_disposed) return;

        float totalValue = ShimmerMath.ComputeAnimatedRange(_duration, _repeatDelay);
        _animatedRange = totalValue;

        if (_valueAnimator == null && !createIfMissing) return;

        if (_valueAnimator != null)
        {
            _valueAnimator.RemoveAllUpdateListeners();
            _valueAnimator.Cancel();
            _valueAnimator.Dispose();
            _valueAnimator = null;
        }

        _valueAnimator = ValueAnimator.OfFloat(0f, totalValue);
        _valueAnimator!.SetDuration(_duration + _repeatDelay);
        _valueAnimator.RepeatCount = ValueAnimator.Infinite;
        _valueAnimator.RepeatMode = ValueAnimatorRepeatMode.Restart;
        _valueAnimator.SetInterpolator(Interpolator);
        _valueAnimator.AddUpdateListener(this);

        if (!createIfMissing)
        {
            UpdateAnimatorRunningState();
        }
    }

    public void OnAnimationUpdate(ValueAnimator animation)
    {
        if (_disposed) return;

        if (_childrenDirty)
        {
            RebuildChildCache();
        }

        // Only re-evaluate shared shaders when layout, child list, or a child's appearance changed.
        if (_useSharedShader && _staggerDelay == 0 && _sharedShaderDirty)
        {
            SyncSharedShader();
        }

        // Avoids boxing a Java.Lang.Float per tick; equals AnimatedValue for a 0..range animator.
        float progress = animation.AnimatedFraction * _animatedRange;
        _lastProgress = progress;

        // When sharing a single shader without stagger, update its local matrix ONCE for all
        // matching children instead of N times per frame inside every child's Draw().
        bool hasSharedMatrix = _sharedShader != null && _staggerDelay == 0;
        if (hasSharedMatrix)
        {
            UpdateSharedShaderMatrix(progress);
        }

        float stagger = (float)_staggerDelay / Math.Max(_duration, 1);
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var host = _trackedChildren[i];
            if (host.IsHostDisposed) continue;
            var drawable = host.ShimmerDrawable;
            if (!drawable.IsClockParticipant) continue;
            if (!drawable.IsExternallyDriven)
            {
                drawable.IsExternallyDriven = true;
            }
            if (hasSharedMatrix && drawable.IsUsingSharedShader)
            {
                drawable.SetSharedProgress(progress);
            }
            else
            {
                drawable.Progress = stagger > 0f ? StaggeredProgress(progress, i, stagger, _animatedRange) : progress;
            }
        }
    }

    private void UpdateSharedShaderMatrix(float rawOffset)
    {
        var shader = _sharedShader;
        if (shader == null || rawOffset > 1f) return;

        ShimmerStyle effectiveStyle = _sharedAppearance.ReduceMotion ? ShimmerStyle.Pulse : _sharedAppearance.Style;
        if (effectiveStyle != ShimmerStyle.Sweep)
        {
            if (!_sharedMatrixIsIdentity)
            {
                _sharedMatrix.Reset();
                shader.SetLocalMatrix(_sharedMatrix);
                _sharedMatrixIsIdentity = true;
            }
            return;
        }

        _sharedMatrixIsIdentity = false;
        float width = _sharedWidth;
        float height = _sharedHeight;
        var (dx, dy) = ShimmerMath.ComputeSweepOffset(rawOffset, width, height, (int)_sharedAppearance.Direction);

        if (_sharedAppearance.Shape == ShimmerShape.Linear)
        {
            _sharedMatrix.SetRotate(_sharedAppearance.Angle, width / 2f, height / 2f);
            _sharedMatrix.PostTranslate(dx, dy);
        }
        else
        {
            _sharedMatrix.SetTranslate(dx, dy);
        }
        shader.SetLocalMatrix(_sharedMatrix);
    }

    /// <summary>
    /// Shifts the shared progress back by <paramref name="index"/> stagger steps, wrapped into
    /// the clock's <c>[0, range)</c> cycle (sweep plus repeat delay), so every child keeps the
    /// same sweep length and pause, just later.
    /// </summary>
    internal static float StaggeredProgress(float progress, int index, float stagger, float range)
        => ShimmerMath.StaggeredProgress(progress, index, stagger, range);

    private void RebuildChildCache()
    {
        // Release children that left the group as part of a removed nested subtree. The root's
        // OnViewRemoved callback only receives that subtree root, not every shimmer inside it.
        _childSet.Clear();
        _childSet.UnionWith(_trackedChildren);
        _trackedChildren.Clear();
        CollectShimmerViews(this, _trackedChildren);

        float stagger = (float)_staggerDelay / Math.Max(_duration, 1);
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var child = _trackedChildren[i];
            // Remove() returning false means the child wasn't tracked before: claim and subscribe it.
            if (!_childSet.Remove(child) && !child.IsHostDisposed)
            {
                var drawable = child.ShimmerDrawable;
                drawable.IsExternallyDriven = true;
                drawable.Progress = stagger > 0f
                    ? StaggeredProgress(_lastProgress, i, stagger, _animatedRange)
                    : _lastProgress;
                drawable.LoadingStateChanged += OnChildActivityChanged;
                drawable.HostVisibilityChanged += OnChildActivityChanged;
                drawable.AppearanceChanged += OnChildAppearanceChanged;
            }
        }

        // Whatever is left was tracked before but is no longer in the tree.
        foreach (var previousChild in _childSet)
        {
            ReleaseChild(previousChild);
        }
        _childSet.Clear();

        _childrenDirty = false;
        _sharedShaderDirty = true;
        if (_useSharedShader) SyncSharedShader();
    }

    private void ReleaseChild(IShimmerHost child, bool teardown = false)
    {
        if (child.IsHostDisposed) return;
        var drawable = child.ShimmerDrawable;
        if (drawable.IsDisposed) return;

        drawable.LoadingStateChanged -= OnChildActivityChanged;
        drawable.HostVisibilityChanged -= OnChildActivityChanged;
        drawable.AppearanceChanged -= OnChildAppearanceChanged;

        if (teardown)
        {
            drawable.DetachSharedShader();
        }
        else
        {
            drawable.ClearSharedShader();
            drawable.IsExternallyDriven = false;
        }
    }

    private readonly record struct Appearance(
        int BaseColor, int HighlightColor, float Intensity, float Dropoff,
        ShimmerShape Shape, ShimmerStyle Style, bool UseMask, bool MaskUsesBaseColor,
        float Angle, ShimmerDirection Direction, bool ReduceMotion)
    {
        // ResolvedDirection, not Direction: two StartToEnd children in opposite layout
        // directions sweep opposite ways and so need different shader matrices.
        public static Appearance From(ShimmerDrawable d) => new(
            d.BaseColor.ToArgb(), d.HighlightColor.ToArgb(), d.Intensity, d.Dropoff,
            d.Shape, d.Style, d.UseMask, d.MaskUsesBaseColor, d.Angle, d.ResolvedDirection, d.ReduceMotion);
    }

    // The first laid-out child defines the shared appearance/size; children matching it exactly
    // borrow its shader (the per-frame matrix math is identical when sizes match), the rest keep their own.
    private void SyncSharedShader()
    {
        _sharedShaderDirty = false;
        if (_disposed) return;

        if (_staggerDelay > 0)
        {
            ReleaseSharedShader();
            return;
        }

        IShimmerHost? reference = null;
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var child = _trackedChildren[i];
            if (!child.IsHostDisposed
                && child.ShimmerDrawable.IsClockParticipant
                && child.ShimmerDrawable.HasZeroOrigin
                && child.HostWidth > 0
                && child.HostHeight > 0)
            {
                reference = child;
                break;
            }
        }

        if (reference == null)
        {
            ReleaseSharedShader();
            return;
        }

        var refDrawable = reference.ShimmerDrawable;
        var refAppearance = Appearance.From(refDrawable);
        int refWidth = reference.HostWidth;
        int refHeight = reference.HostHeight;
        bool stale = _sharedShader == null
            || refWidth != _sharedWidth
            || refHeight != _sharedHeight
            || refAppearance != _sharedAppearance;

        if (stale)
        {
            // Detach children without allocating throwaway per-child shaders before disposing the old shared one.
            for (int i = 0; i < _trackedChildren.Count; i++)
            {
                var child = _trackedChildren[i];
                if (!child.IsHostDisposed) child.ShimmerDrawable.DetachSharedShader();
            }
            _sharedShader?.Dispose();

            _sharedShader = ShimmerDrawable.BuildShader(
                refDrawable.BaseColor, refDrawable.HighlightColor, refDrawable.Intensity, refDrawable.Dropoff,
                refDrawable.Shape, refDrawable.UseMask, refDrawable.MaskUsesBaseColor, refWidth, refHeight);
            _sharedWidth = refWidth;
            _sharedHeight = refHeight;
            _sharedAppearance = refAppearance;
            _sharedMatrixIsIdentity = false;
            UpdateSharedShaderMatrix(_lastProgress);
        }

        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var child = _trackedChildren[i];
            if (child.IsHostDisposed) continue;
            var drawable = child.ShimmerDrawable;
            if (drawable.IsClockParticipant
                && drawable.HasZeroOrigin
                && child.HostWidth == _sharedWidth
                && child.HostHeight == _sharedHeight
                && Appearance.From(drawable) == _sharedAppearance)
            {
                drawable.SetSharedShader(_sharedShader!, matrixManagedExternally: true, appliedProgress: _lastProgress);
            }
            else
            {
                drawable.ClearSharedShader();
            }
        }
    }

    private void ReleaseSharedShader()
    {
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var child = _trackedChildren[i];
            if (!child.IsHostDisposed) child.ShimmerDrawable.ClearSharedShader();
        }
        _sharedShader?.Dispose();
        _sharedShader = null;
        _sharedMatrixIsIdentity = false;
    }

    private static void CollectShimmerViews(ViewGroup root, List<IShimmerHost> result)
    {
        for (int i = 0; i < root.ChildCount; i++)
        {
            var child = root.GetChildAt(i);
            // Stop at nested ShimmerGroups so an outer group does not steal children from an inner one.
            if (child is ShimmerGroup) continue;
            if (child is IShimmerHost shimmerHost)
                result.Add(shimmerHost);
            // A shimmer frame can itself contain shimmer widgets; track both levels.
            if (child is ViewGroup group)
                CollectShimmerViews(group, result);
        }
    }

    // OnViewAdded/OnViewRemoved (rather than overriding AddView/RemoveView) fire for every
    // removal path Android exposes - RemoveViewAt, RemoveViews, RemoveAllViews - not just the
    // single-child overloads, so the cache can't go stale via those other entry points.
    public override void OnViewAdded(View? child)
    {
        base.OnViewAdded(child);
        _childrenDirty = true;
        RefreshChildren();
    }

    public override void OnViewRemoved(View? child)
    {
        base.OnViewRemoved(child);
        _childrenDirty = true;

        // A child leaving the group is no longer synchronized by this group's clock; let it
        // resume driving its own animator (it would otherwise stay externally-driven forever,
        // frozen at its last-received Progress value).
        if (child is not ShimmerGroup)
        {
            if (child is IShimmerHost shimmerHost)
                ReleaseChild(shimmerHost);
            if (child is ViewGroup group)
                ReleaseShimmerViews(group);
        }

        RefreshChildren();
    }

    private void ReleaseShimmerViews(ViewGroup root)
    {
        for (int i = 0; i < root.ChildCount; i++)
        {
            var child = root.GetChildAt(i);
            if (child is ShimmerGroup) continue;
            if (child is IShimmerHost shimmerHost)
                ReleaseChild(shimmerHost);
            if (child is ViewGroup group)
                ReleaseShimmerViews(group);
        }
    }

    protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
    {
        base.OnLayout(changed, left, top, right, bottom);

        // Changes inside nested ViewGroups don't propagate through this group's OnViewAdded /
        // OnViewRemoved callbacks, but they do request a layout from their ancestors. Refreshing
        // here (not lazily on a tick) also matters because the clock is stopped while nothing is
        // loading, so there may be no ticks to notice a newly added loading child.
        _childrenDirty = true;
        _sharedShaderDirty = true;
        RefreshChildren();
    }

    protected override void OnVisibilityChanged(View changedView, ViewStates visibility)
    {
        base.OnVisibilityChanged(changedView, visibility);
        UpdateAnimatorRunningState();
    }

    public override void OnWindowFocusChanged(bool hasWindowFocus)
    {
        base.OnWindowFocusChanged(hasWindowFocus);
        _hasWindowFocus = hasWindowFocus;
        UpdateAnimatorRunningState();
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        // Seed the real focus state: a group attached while the window is unfocused (e.g. behind a
        // dialog or in a not-yet-resumed activity) must not run its clock until focus is confirmed.
        // ShimmerFrameLayout already seeds its own focus flag on attach; this keeps the group in parity.
        _hasWindowFocus = HasWindowFocus;
        if (!_userStopped)
        {
            _isStarted = true;
            UpdateAnimatorRunningState();
        }
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _isStarted = false;
        UpdateAnimatorRunningState();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _isStarted = false;

            if (_valueAnimator != null)
            {
                _valueAnimator.RemoveAllUpdateListeners();
                if (_valueAnimator.IsStarted) _valueAnimator.Cancel();
                _valueAnimator.Dispose();
                _valueAnimator = null;
            }

            for (int i = 0; i < _trackedChildren.Count; i++)
            {
                ReleaseChild(_trackedChildren[i], teardown: true);
            }
            _trackedChildren.Clear();
            _childSet.Clear();

            _sharedShader?.Dispose();
            _sharedShader = null;
            _sharedMatrix.Dispose();
        }
        base.Dispose(disposing);
    }
}
