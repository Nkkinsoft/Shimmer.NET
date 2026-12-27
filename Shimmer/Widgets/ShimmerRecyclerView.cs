using Android.Animation;
using Android.Content;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Views.Animations;
using AndroidX.RecyclerView.Widget;
using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;

namespace Shimmer.NET.Widgets;

/// <summary>
/// A specialized RecyclerView that simplifies showing a shimmer loading state.
/// Use <see cref="ShowLoading(int, int)"/> for XML row layouts or
/// <see cref="ShowLoading(Func{Context, View}, int)"/> for code-built presets, with a single
/// synchronized clock driving every visible placeholder row in lockstep.
/// </summary>
[Register("shimmer.net.widgets.ShimmerRecyclerView")]
public class ShimmerRecyclerView : RecyclerView, ValueAnimator.IAnimatorUpdateListener
{
    private Adapter? _originalAdapter;
    private ShimmerAdapter? _shimmerAdapter;
    private ValueAnimator? _clockAnimator;
    private long _duration = 1000L;
    private long _repeatDelay = 0L;
    private long _staggerDelay = 0L;
    private float _animatedRange = 1f;
    private bool _windowFocused = true;
    private bool _disposed;

    // Active placeholder shimmer hosts currently attached to this RecyclerView.
    private readonly List<IShimmerHost> _activeHosts = new();

    public ShimmerRecyclerView(Context context) : base(context) { Init(null, 0); }
    public ShimmerRecyclerView(Context context, IAttributeSet attrs) : base(context, attrs) { Init(attrs, 0); }
    public ShimmerRecyclerView(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr) { Init(attrs, defStyleAttr); }

    // Required so the .NET-for-Android runtime can activate a managed peer for an existing
    // Java-side instance (e.g. XML layout inflation calls the Java constructor directly, which
    // then needs to marshal back to this managed type via this constructor). Without it,
    // inflation fails with "Could not activate JNI Handle ... as managed type".
    protected ShimmerRecyclerView(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    private void Init(IAttributeSet? attrs, int defStyleAttr)
    {
        var cfg = ShimmerAttributeReader.ReadGroup(Context!, attrs, defStyleAttr);
        _duration = ShimmerMath.NormalizeDuration(cfg.Duration);
        _repeatDelay = ShimmerMath.NormalizeRepeatDelay(cfg.RepeatDelay);
        _staggerDelay = ShimmerMath.NormalizeRepeatDelay(cfg.StaggerDelay);
        _animatedRange = ShimmerMath.ComputeAnimatedRange(_duration, _repeatDelay);
    }

    /// <summary>
    /// Gets whether the shimmer placeholder adapter is currently installed.
    /// </summary>
    public bool IsLoading => !_disposed && _shimmerAdapter != null && ReferenceEquals(GetAdapter(), _shimmerAdapter);

    /// <summary>
    /// Gets whether the shared placeholder clock is currently running.
    /// </summary>
    public bool IsClockRunning => !_disposed && _clockAnimator?.IsStarted == true;

    /// <summary>
    /// Gets or sets the shared sweep duration in milliseconds for placeholder rows.
    /// </summary>
    public long Duration
    {
        get => _duration;
        set
        {
            long normalized = ShimmerMath.NormalizeDuration(value);
            if (_duration == normalized) return;
            _duration = normalized;
            ResetClock();
        }
    }

    /// <summary>
    /// Gets or sets the pause between shared sweeps in milliseconds for placeholder rows.
    /// </summary>
    public long RepeatDelay
    {
        get => _repeatDelay;
        set
        {
            long normalized = ShimmerMath.NormalizeRepeatDelay(value);
            if (_repeatDelay == normalized) return;
            _repeatDelay = normalized;
            ResetClock();
        }
    }

    /// <summary>
    /// Gets or sets an optional per-row phase offset in milliseconds for a cascading ripple across
    /// visible placeholder rows. 0 keeps all visible rows perfectly synchronized.
    /// </summary>
    public long StaggerDelay
    {
        get => _staggerDelay;
        set => _staggerDelay = ShimmerMath.NormalizeRepeatDelay(value);
    }

    /// <summary>
    /// Gets or sets the interpolator used by the shared placeholder clock.
    /// </summary>
    public IInterpolator Interpolator
    {
        get => field;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(field, value)) return;
            field = value;
            ResetClock();
        }
    } = ShimmerDrawable.SharedLinearInterpolator;

    /// <summary>
    /// Displays a shimmering loading state using the specified layout resource.
    /// </summary>
    /// <param name="loadingLayoutId">The layout resource ID to use as a placeholder.</param>
    /// <param name="itemCount">How many placeholders to show.</param>
    public void ShowLoading(int loadingLayoutId, int itemCount = 10)
    {
        if (loadingLayoutId <= 0) throw new ArgumentOutOfRangeException(nameof(loadingLayoutId));
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));
        if (_disposed) return;

        InstallShimmerAdapter(new ShimmerAdapter(this, loadingLayoutId, viewFactory: null, itemCount));
    }

    /// <summary>
    /// Displays a shimmering loading state using a code-behind view factory (for example,
    /// <c>ctx =&gt; ShimmerPresets.CreateMediaRow(ctx)</c>), without requiring an XML row layout.
    /// </summary>
    /// <param name="viewFactory">Factory that creates a placeholder item view for each ViewHolder.</param>
    /// <param name="itemCount">How many placeholders to show.</param>
    public void ShowLoading(Func<Context, View> viewFactory, int itemCount = 10)
    {
        ArgumentNullException.ThrowIfNull(viewFactory);
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));
        if (_disposed) return;

        InstallShimmerAdapter(new ShimmerAdapter(this, layoutId: 0, viewFactory, itemCount));
    }

    private void InstallShimmerAdapter(ShimmerAdapter newAdapter)
    {
        var currentAdapter = GetAdapter();
        if (currentAdapter is not ShimmerAdapter)
        {
            _originalAdapter = currentAdapter;
        }

        ReleaseAllActiveHosts();
        var previousShimmerAdapter = _shimmerAdapter;
        _shimmerAdapter = newAdapter;
        SetAdapter(_shimmerAdapter);
        previousShimmerAdapter?.Dispose();
        UpdateClockState();
    }

    /// <summary>
    /// Hides the loading state and restores the original adapter.
    /// </summary>
    public void HideLoading()
    {
        if (_disposed) return;

        var shimmerAdapter = _shimmerAdapter;
        if (ReferenceEquals(GetAdapter(), shimmerAdapter))
        {
            SetAdapter(_originalAdapter);
        }

        ReleaseAllActiveHosts();
        // If the caller already installed a real adapter, leave it in place and only release
        // our placeholder adapter. This makes both common orderings safe:
        // HideLoading(); SetAdapter(real) and SetAdapter(real); HideLoading().
        _shimmerAdapter = null;
        _originalAdapter = null;
        shimmerAdapter?.Dispose();
        UpdateClockState();
    }

    private void AttachPlaceholderView(View itemView)
    {
        if (_disposed) return;
        CollectAndRegisterHosts(itemView);
        UpdateClockState();
    }

    private void DetachPlaceholderView(View itemView)
    {
        UnregisterHosts(itemView);
        UpdateClockState();
    }

    private void CollectAndRegisterHosts(View view)
    {
        if (view is ShimmerGroup) return;

        if (view is IShimmerHost host && !host.IsHostDisposed)
        {
            var drawable = host.ShimmerDrawable;
            drawable.IsExternallyDriven = true;
            if (!_activeHosts.Contains(host))
            {
                _activeHosts.Add(host);
                drawable.LoadingStateChanged += OnHostActivityChanged;
                drawable.HostVisibilityChanged += OnHostActivityChanged;
            }
        }

        if (view is ViewGroup group)
        {
            for (int i = 0; i < group.ChildCount; i++)
            {
                var child = group.GetChildAt(i);
                if (child != null) CollectAndRegisterHosts(child);
            }
        }
    }

    private void UnregisterHosts(View view)
    {
        if (view is ShimmerGroup) return;

        if (view is IShimmerHost host)
        {
            if (_activeHosts.Remove(host) && !host.IsHostDisposed && !host.ShimmerDrawable.IsDisposed)
            {
                var drawable = host.ShimmerDrawable;
                drawable.LoadingStateChanged -= OnHostActivityChanged;
                drawable.HostVisibilityChanged -= OnHostActivityChanged;
                drawable.IsExternallyDriven = false;
            }
        }

        if (view is ViewGroup group)
        {
            for (int i = 0; i < group.ChildCount; i++)
            {
                var child = group.GetChildAt(i);
                if (child != null) UnregisterHosts(child);
            }
        }
    }

    private void ReleaseAllActiveHosts(bool teardown = false)
    {
        for (int i = 0; i < _activeHosts.Count; i++)
        {
            var host = _activeHosts[i];
            if (!host.IsHostDisposed && !host.ShimmerDrawable.IsDisposed)
            {
                var drawable = host.ShimmerDrawable;
                drawable.LoadingStateChanged -= OnHostActivityChanged;
                drawable.HostVisibilityChanged -= OnHostActivityChanged;
                if (!teardown) drawable.IsExternallyDriven = false;
            }
        }
        _activeHosts.Clear();
    }

    private void ResetClock(bool createIfMissing = false)
    {
        if (_disposed) return;

        _animatedRange = ShimmerMath.ComputeAnimatedRange(_duration, _repeatDelay);
        if (_clockAnimator == null && !createIfMissing) return;

        if (_clockAnimator != null)
        {
            _clockAnimator.RemoveAllUpdateListeners();
            if (_clockAnimator.IsStarted) _clockAnimator.Cancel();
            _clockAnimator.Dispose();
            _clockAnimator = null;
        }

        _clockAnimator = ValueAnimator.OfFloat(0f, _animatedRange);
        _clockAnimator!.SetDuration(_duration + _repeatDelay);
        _clockAnimator.RepeatCount = ValueAnimator.Infinite;
        _clockAnimator.RepeatMode = ValueAnimatorRepeatMode.Restart;
        _clockAnimator.SetInterpolator(Interpolator);
        _clockAnimator.AddUpdateListener(this);

        if (!createIfMissing)
        {
            UpdateClockState();
        }
    }

    private void OnHostActivityChanged(object? sender, EventArgs e) => UpdateClockState();

    private bool HasClockParticipant()
    {
        for (int i = 0; i < _activeHosts.Count; i++)
        {
            var host = _activeHosts[i];
            if (!host.IsHostDisposed && host.ShimmerDrawable.IsClockParticipant) return true;
        }
        return false;
    }

    private void UpdateClockState()
    {
        if (_disposed) return;

        bool shouldRun = IsLoading && IsAttachedToWindow && IsShown && _windowFocused && HasClockParticipant();
        if (shouldRun)
        {
            if (_clockAnimator == null)
            {
                ResetClock(createIfMissing: true);
            }
            if (_clockAnimator != null && !_clockAnimator.IsStarted)
            {
                _clockAnimator.Start();
            }
        }
        else if (_clockAnimator != null && _clockAnimator.IsStarted)
        {
            _clockAnimator.Cancel();
        }
    }

    public void OnAnimationUpdate(ValueAnimator animation)
    {
        if (_disposed || _activeHosts.Count == 0) return;

        float progress = animation.AnimatedFraction * _animatedRange;
        float stagger = (float)_staggerDelay / Math.Max(_duration, 1);

        for (int i = 0; i < _activeHosts.Count; i++)
        {
            var host = _activeHosts[i];
            if (host.IsHostDisposed) continue;
            var drawable = host.ShimmerDrawable;
            if (!drawable.IsClockParticipant) continue;
            if (!drawable.IsExternallyDriven)
            {
                drawable.IsExternallyDriven = true;
            }
            drawable.Progress = stagger > 0f
                ? ShimmerMath.StaggeredProgress(progress, i, stagger, _animatedRange)
                : progress;
        }
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        _windowFocused = HasWindowFocus;
        UpdateClockState();
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        UpdateClockState();
    }

    protected override void OnVisibilityChanged(View changedView, ViewStates visibility)
    {
        base.OnVisibilityChanged(changedView, visibility);
        UpdateClockState();
    }

    public override void OnWindowFocusChanged(bool hasWindowFocus)
    {
        base.OnWindowFocusChanged(hasWindowFocus);
        _windowFocused = hasWindowFocus;
        UpdateClockState();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;

            if (_clockAnimator != null)
            {
                _clockAnimator.RemoveAllUpdateListeners();
                if (_clockAnimator.IsStarted) _clockAnimator.Cancel();
                _clockAnimator.Dispose();
                _clockAnimator = null;
            }

            ReleaseAllActiveHosts(teardown: true);

            var shimmerAdapter = _shimmerAdapter;
            if (ReferenceEquals(GetAdapter(), shimmerAdapter))
            {
                SetAdapter(null);
            }

            _shimmerAdapter = null;
            _originalAdapter = null;
            shimmerAdapter?.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class ShimmerAdapter : Adapter
    {
        private readonly WeakReference<ShimmerRecyclerView>? _owner;
        private readonly int _layoutId;
        private readonly Func<Context, View>? _viewFactory;
        private readonly int _count;
        private LayoutInflater? _inflater;

        public ShimmerAdapter(ShimmerRecyclerView owner, int layoutId, Func<Context, View>? viewFactory, int count)
        {
            _owner = new WeakReference<ShimmerRecyclerView>(owner);
            _layoutId = layoutId;
            _viewFactory = viewFactory;
            _count = count;
        }

        private ShimmerAdapter(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        public override int ItemCount => _count;

        public override void OnBindViewHolder(ViewHolder holder, int position)
        {
            // No data binding needed for shimmer placeholders
        }

        public override ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            View view;
            if (_viewFactory != null)
            {
                view = _viewFactory(parent.Context!)
                    ?? throw new InvalidOperationException("ShimmerRecyclerView viewFactory returned null.");
            }
            else
            {
                _inflater ??= LayoutInflater.From(parent.Context);
                view = _inflater!.Inflate(_layoutId, parent, false)!;
            }
            return new ShimmerViewHolder(view);
        }

        public override void OnViewAttachedToWindow(Java.Lang.Object holder)
        {
            base.OnViewAttachedToWindow(holder);
            if (holder is ShimmerViewHolder vh && _owner != null && _owner.TryGetTarget(out var owner))
            {
                owner.AttachPlaceholderView(vh.ItemView);
            }
        }

        public override void OnViewDetachedFromWindow(Java.Lang.Object holder)
        {
            base.OnViewDetachedFromWindow(holder);
            if (holder is ShimmerViewHolder vh && _owner != null && _owner.TryGetTarget(out var owner))
            {
                owner.DetachPlaceholderView(vh.ItemView);
            }
        }

        public override void OnViewRecycled(Java.Lang.Object holder)
        {
            base.OnViewRecycled(holder);
            if (holder is ShimmerViewHolder vh && _owner != null && _owner.TryGetTarget(out var owner))
            {
                owner.DetachPlaceholderView(vh.ItemView);
            }
        }

        private sealed class ShimmerViewHolder : ViewHolder
        {
            public ShimmerViewHolder(View itemView) : base(itemView) { }
            private ShimmerViewHolder(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }
        }
    }
}
