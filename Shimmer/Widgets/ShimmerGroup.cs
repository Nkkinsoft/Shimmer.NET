using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;

namespace Shimmer.NET.Widgets;

/// <summary>
/// A container (LinearLayout) that synchronizes the shimmer animation for all
/// nested ShimmerFrameLayout children. This ensures a perfectly unified "sweep"
/// across several independent views.
/// </summary>
[Register("shimmer.net.widgets.ShimmerGroup")]
public class ShimmerGroup : LinearLayout, ValueAnimator.IAnimatorUpdateListener
{
    private ValueAnimator? _valueAnimator;
    private long _duration = 1000L;
    private long _repeatDelay = 0L;
    private long _staggerDelay = 0L;
    private bool _isStarted = false;
    private float _animatedRange = 1f;

    // Flattened cache of descendant ShimmerFrameLayouts, rebuilt lazily whenever the view
    // hierarchy changes, so each animation tick just iterates a flat list instead of
    // re-walking the whole ViewGroup tree every ~16ms.
    private readonly List<ShimmerFrameLayout> _trackedChildren = new();
    private bool _childrenDirty = true;

    // Scratch set reused by RebuildChildCache (which runs on every layout pass) so diffing the
    // old and new child lists is O(n) and allocation-free instead of O(n^2) List.Contains calls.
    private readonly HashSet<ShimmerFrameLayout> _childSet = new();

    // The clock only runs while attached, window-focused, and at least one child is loading.
    private bool _hasActiveChildren = false;
    private bool _hasWindowFocus = true;

    private bool _useSharedShader = false;
    private Shader? _sharedShader;
    private Appearance _sharedAppearance;
    private int _sharedWidth;
    private int _sharedHeight;

    public ShimmerGroup(Context context) : base(context) { Init(null); }
    public ShimmerGroup(Context context, IAttributeSet attrs) : base(context, attrs) { Init(attrs); }
    public ShimmerGroup(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr) { Init(attrs); }

    // Required so the .NET-for-Android runtime can activate a managed peer for an existing
    // Java-side instance (e.g. XML layout inflation calls the Java constructor directly, which
    // then needs to marshal back to this managed type via this constructor). Without it,
    // inflation fails with "Could not activate JNI Handle ... as managed type".
    protected ShimmerGroup(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    private void Init(IAttributeSet? attrs)
    {
        // Fields are set directly so the animator is built once, not once per attribute.
        var cfg = ShimmerAttributeReader.ReadGroup(Context!, attrs);
        _duration = Math.Max(1L, cfg.Duration);
        _repeatDelay = Math.Max(0L, cfg.RepeatDelay);
        _staggerDelay = Math.Max(0L, cfg.StaggerDelay);
        _useSharedShader = cfg.UseSharedShader;
        ResetAnimation();
    }

    /// <summary>
    /// Gets or sets the shared sweep duration in milliseconds.
    /// </summary>
    public long Duration
    {
        get => _duration;
        set { _duration = Math.Max(1L, value); ResetAnimation(); }
    }

    /// <summary>
    /// Gets or sets the pause between shared sweeps in milliseconds.
    /// </summary>
    public long RepeatDelay
    {
        get => _repeatDelay;
        set { _repeatDelay = Math.Max(0L, value); ResetAnimation(); }
    }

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
            long stagger = Math.Max(0L, value);
            if (_staggerDelay == stagger) return;
            _staggerDelay = stagger;
            if (!_useSharedShader) return;
            if (stagger > 0) ReleaseSharedShader();
            else SyncSharedShader();
        }
    }

    /// <summary>
    /// Gets or sets whether children with identical size and appearance share one gradient
    /// shader built by this group instead of each allocating its own. Children that differ
    /// (size, colors, intensity, dropoff, shape, mask, angle, direction, reduce-motion) keep their own shader.
    /// </summary>
    public bool UseSharedShader
    {
        get => _useSharedShader;
        set
        {
            if (_useSharedShader == value) return;
            _useSharedShader = value;
            if (value) SyncSharedShader();
            else ReleaseSharedShader();
        }
    }

    /// <summary>
    /// Gets whether the shared clock is currently ticking (attached, window-focused, and at
    /// least one child loading).
    /// </summary>
    public bool IsClockRunning => _valueAnimator?.IsStarted == true;

    public void Start()
    {
        _isStarted = true;
        UpdateAnimatorRunningState();
    }

    public void Stop()
    {
        _isStarted = false;
        UpdateAnimatorRunningState();
    }

    private void UpdateAnimatorRunningState()
    {
        if (_valueAnimator == null) return;

        // IsShown: a hidden group (Gone itself or under a Gone ancestor) has nothing to sweep.
        bool shouldRun = _isStarted && _hasActiveChildren && _hasWindowFocus && IsShown;
        if (shouldRun && !_valueAnimator.IsStarted) _valueAnimator.Start();
        else if (!shouldRun && _valueAnimator.IsStarted) _valueAnimator.Cancel();
    }

    private void EvaluateActivity()
    {
        bool anyLoading = false;
        foreach (var shimmerView in _trackedChildren)
        {
            if (shimmerView.ShimmerDrawable.IsLoading)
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
        if (_childrenDirty) RebuildChildCache();
        EvaluateActivity();
    }

    private void OnChildLoadingStateChanged(object? sender, EventArgs e) => EvaluateActivity();

    private void ResetAnimation()
    {
        _valueAnimator?.Cancel();
        _valueAnimator?.RemoveAllUpdateListeners();
        _valueAnimator?.Dispose();

        float totalValue = 1f + (float)_repeatDelay / Math.Max(_duration, 1);
        _animatedRange = totalValue;
        _valueAnimator = ValueAnimator.OfFloat(0f, totalValue);
        _valueAnimator!.SetDuration(_duration + _repeatDelay);
        _valueAnimator.RepeatCount = ValueAnimator.Infinite;
        _valueAnimator.RepeatMode = ValueAnimatorRepeatMode.Restart;
        _valueAnimator.AddUpdateListener(this);

        UpdateAnimatorRunningState();
    }

    public void OnAnimationUpdate(ValueAnimator animation)
    {
        if (_childrenDirty)
        {
            RebuildChildCache();
        }

        // Synchronize shared shader if a child's appearance changed since last layout.
        if (_useSharedShader && _staggerDelay == 0)
            SyncSharedShader();

        // Avoids boxing a Java.Lang.Float per tick; equals AnimatedValue for a 0..range animator.
        float progress = animation.AnimatedFraction * _animatedRange;
        float stagger = (float)_staggerDelay / Math.Max(_duration, 1);
        for (int i = 0; i < _trackedChildren.Count; i++)
        {
            var drawable = _trackedChildren[i].ShimmerDrawable;
            if (!drawable.IsExternallyDriven)
            {
                drawable.IsExternallyDriven = true;
            }
            drawable.Progress = stagger > 0f ? StaggeredProgress(progress, i, stagger, _animatedRange) : progress;
        }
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

        foreach (var child in _trackedChildren)
        {
            // Remove() returning false means the child wasn't tracked before: subscribe it.
            if (!_childSet.Remove(child))
            {
                child.ShimmerDrawable.LoadingStateChanged += OnChildLoadingStateChanged;
            }
        }

        // Whatever is left was tracked before but is no longer in the tree.
        foreach (var previousChild in _childSet)
        {
            ReleaseChild(previousChild);
        }
        _childSet.Clear();

        _childrenDirty = false;
        if (_useSharedShader) SyncSharedShader();
    }

    private void ReleaseChild(ShimmerFrameLayout child)
    {
        var drawable = child.ShimmerDrawable;
        drawable.LoadingStateChanged -= OnChildLoadingStateChanged;
        drawable.ClearSharedShader();
        drawable.IsExternallyDriven = false;
    }

    private readonly record struct Appearance(
        int BaseColor, int HighlightColor, float Intensity, float Dropoff,
        ShimmerShape Shape, bool UseMask, bool MaskUsesBaseColor, float Angle, ShimmerDirection Direction, bool ReduceMotion)
    {
        // ResolvedDirection, not Direction: two StartToEnd children in opposite layout
        // directions sweep opposite ways and so need different shader matrices.
        public static Appearance From(ShimmerDrawable d) => new(
            d.BaseColor.ToArgb(), d.HighlightColor.ToArgb(), d.Intensity, d.Dropoff,
            d.Shape, d.UseMask, d.MaskUsesBaseColor, d.Angle, d.ResolvedDirection, d.ReduceMotion);
    }

    // The first laid-out child defines the shared appearance/size; children matching it exactly
    // borrow its shader (the per-frame matrix math is identical when sizes match), the rest keep their own.
    private void SyncSharedShader()
    {
        if (_staggerDelay > 0)
        {
            ReleaseSharedShader();
            return;
        }

        ShimmerFrameLayout? reference = null;
        foreach (var child in _trackedChildren)
        {
            if (child.Width > 0 && child.Height > 0)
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
        bool stale = _sharedShader == null
            || reference.Width != _sharedWidth
            || reference.Height != _sharedHeight
            || refAppearance != _sharedAppearance;

        if (stale)
        {
            // Detach children from the old shader before it is disposed.
            foreach (var child in _trackedChildren) child.ShimmerDrawable.ClearSharedShader();
            _sharedShader?.Dispose();

            _sharedShader = ShimmerDrawable.BuildShader(
                refDrawable.BaseColor, refDrawable.HighlightColor, refDrawable.Intensity, refDrawable.Dropoff,
                refDrawable.Shape, refDrawable.UseMask, refDrawable.MaskUsesBaseColor, reference.Width, reference.Height);
            _sharedWidth = reference.Width;
            _sharedHeight = reference.Height;
            _sharedAppearance = refAppearance;
        }

        foreach (var child in _trackedChildren)
        {
            var drawable = child.ShimmerDrawable;
            if (child.Width == _sharedWidth && child.Height == _sharedHeight && Appearance.From(drawable) == _sharedAppearance)
            {
                drawable.SetSharedShader(_sharedShader!);
            }
            else
            {
                drawable.ClearSharedShader();
            }
        }
    }

    private void ReleaseSharedShader()
    {
        foreach (var child in _trackedChildren) child.ShimmerDrawable.ClearSharedShader();
        _sharedShader?.Dispose();
        _sharedShader = null;
    }

    private static void CollectShimmerViews(ViewGroup root, List<ShimmerFrameLayout> result)
    {
        for (int i = 0; i < root.ChildCount; i++)
        {
            var child = root.GetChildAt(i);
            if (child is ShimmerFrameLayout shimmerView)
                result.Add(shimmerView);
            // A shimmer frame can itself contain shimmer frames; track both levels.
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
        if (child is ShimmerFrameLayout shimmerView)
            ReleaseChild(shimmerView);
        if (child is ViewGroup group)
            ReleaseShimmerViews(group);

        RefreshChildren();
    }

    private void ReleaseShimmerViews(ViewGroup root)
    {
        for (int i = 0; i < root.ChildCount; i++)
        {
            var child = root.GetChildAt(i);
            if (child is ShimmerFrameLayout shimmerView)
                ReleaseChild(shimmerView);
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
        Start();
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _valueAnimator?.Cancel();
            _valueAnimator?.RemoveAllUpdateListeners();
            _valueAnimator?.Dispose();

            foreach (var shimmerView in _trackedChildren)
            {
                ReleaseChild(shimmerView);
            }
            _trackedChildren.Clear();
            _sharedShader?.Dispose();
            _sharedShader = null;
        }
        base.Dispose(disposing);
    }
}
