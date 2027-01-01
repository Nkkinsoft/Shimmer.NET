using Android.Animation;
using Android.Content;
using Android.Graphics;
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
    private readonly Matrix _sharedMatrix = new();
    private Adapter? _originalAdapter;
    private ShimmerAdapter? _shimmerAdapter;
    private ValueAnimator? _clockAnimator;
    private long _duration = 1000L;
    private long _repeatDelay = 0L;
    private long _staggerDelay = 0L;
    private float _animatedRange = 1f;
    private float _lastProgress = 0f;
    private bool _isAttached;
    private bool _userPaused;
    private bool _windowFocused = true;
    private bool _useSharedShader = false;
    private bool _sharedShaderDirty = true;
    private bool _sharedMatrixIsIdentity = false;
    private Shader? _sharedShader;
    private Appearance _sharedAppearance;
    private int _sharedWidth;
    private int _sharedHeight;
    private bool _disposed;

    // Active placeholder rows currently attached to this RecyclerView, tracked per ViewHolder so
    // stagger offsets follow BindingAdapterPosition instead of attach/recycle list order.
    private readonly List<TrackedRow> _activeRows = new();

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
        _useSharedShader = cfg.UseSharedShader;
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
    /// Temporarily pauses the shared placeholder clock without replacing the loading adapter.
    /// Call from Activity/Fragment lifecycle callbacks (e.g. <c>OnPause</c>).
    /// </summary>
    public void Pause()
    {
        _userPaused = true;
        UpdateClockState();
    }

    /// <summary>
    /// Resumes the shared placeholder clock previously stopped by <see cref="Pause"/>.
    /// </summary>
    public void Resume()
    {
        _userPaused = false;
        UpdateClockState();
    }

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
    /// visible placeholder rows (indexed by adapter position). 0 keeps all visible rows perfectly
    /// synchronized. Staggered rows each need their own shader matrix, so
    /// <see cref="UseSharedShader"/> has no effect while this is above 0.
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
    /// Gets or sets whether placeholder shimmer widgets with identical size and appearance share
    /// a single gradient shader and once-per-frame local matrix instead of allocating one per row.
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

    private void AttachPlaceholderHolder(ViewHolder holder)
    {
        if (_disposed) return;

        TrackedRow? row = null;
        for (int i = 0; i < _activeRows.Count; i++)
        {
            if (ReferenceEquals(_activeRows[i].Holder, holder))
            {
                row = _activeRows[i];
                break;
            }
        }

        if (row == null)
        {
            row = new TrackedRow(holder);
            _activeRows.Add(row);
        }

        int rowIndex = GetRowPosition(holder, _activeRows.Count - 1);
        float stagger = (float)_staggerDelay / Math.Max(_duration, 1);
        float initialProgress = stagger > 0f
            ? ShimmerMath.StaggeredProgress(_lastProgress, rowIndex, stagger, _animatedRange)
            : _lastProgress;

        CollectAndRegisterHosts(holder.ItemView, row.Hosts, initialProgress);
        _sharedShaderDirty = true;
        if (_useSharedShader && _staggerDelay == 0)
        {
            SyncSharedShader();
        }
        UpdateClockState();
    }

    private void DetachPlaceholderHolder(ViewHolder holder)
    {
        for (int i = _activeRows.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(_activeRows[i].Holder, holder)) continue;

            var hosts = _activeRows[i].Hosts;
            for (int j = 0; j < hosts.Count; j++)
            {
                DetachTrackedHost(hosts[j]);
            }
            _activeRows.RemoveAt(i);
            break;
        }

        _sharedShaderDirty = true;
        if (_useSharedShader && _staggerDelay == 0)
        {
            SyncSharedShader();
        }
        UpdateClockState();
    }

    private void CollectAndRegisterHosts(View view, List<IShimmerHost> rowHosts, float initialProgress)
    {
        if (view is ShimmerGroup) return;

        if (view is IShimmerHost host && !host.IsHostDisposed)
        {
            var drawable = host.ShimmerDrawable;
            drawable.IsExternallyDriven = true;
            drawable.Progress = initialProgress;
            if (!rowHosts.Contains(host))
            {
                rowHosts.Add(host);
                drawable.LoadingStateChanged += OnHostActivityChanged;
                drawable.HostVisibilityChanged += OnHostActivityChanged;
                drawable.AppearanceChanged += OnHostAppearanceChanged;
            }
        }

        if (view is ViewGroup group)
        {
            for (int i = 0; i < group.ChildCount; i++)
            {
                var child = group.GetChildAt(i);
                if (child != null) CollectAndRegisterHosts(child, rowHosts, initialProgress);
            }
        }
    }

    private void DetachTrackedHost(IShimmerHost host)
    {
        if (host.IsHostDisposed) return;
        var drawable = host.ShimmerDrawable;
        if (drawable.IsDisposed) return;

        drawable.LoadingStateChanged -= OnHostActivityChanged;
        drawable.HostVisibilityChanged -= OnHostActivityChanged;
        drawable.AppearanceChanged -= OnHostAppearanceChanged;
        // Placeholder views belong exclusively to our private ShimmerAdapter and are recycled
        // or discarded; keep IsExternallyDriven = true so detaching never spins up throwaway
        // per-row ValueAnimators during scrolling or adapter swaps.
        drawable.DetachSharedShader();
    }

    private void ReleaseAllActiveHosts()
    {
        for (int r = 0; r < _activeRows.Count; r++)
        {
            var hosts = _activeRows[r].Hosts;
            for (int i = 0; i < hosts.Count; i++)
            {
                DetachTrackedHost(hosts[i]);
            }
        }
        _activeRows.Clear();
        _sharedShader?.Dispose();
        _sharedShader = null;
        _sharedMatrixIsIdentity = false;
        _sharedShaderDirty = true;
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

    private void OnHostActivityChanged(object? sender, EventArgs e)
    {
        _sharedShaderDirty = true;
        UpdateClockState();
    }

    private void OnHostAppearanceChanged(object? sender, EventArgs e)
    {
        _sharedShaderDirty = true;
        if (!IsClockRunning && _useSharedShader && _staggerDelay == 0)
        {
            SyncSharedShader();
        }
    }

    private bool HasClockParticipant()
    {
        for (int r = 0; r < _activeRows.Count; r++)
        {
            var hosts = _activeRows[r].Hosts;
            for (int i = 0; i < hosts.Count; i++)
            {
                var host = hosts[i];
                if (!host.IsHostDisposed && host.ShimmerDrawable.IsClockParticipant) return true;
            }
        }
        return false;
    }

    private void UpdateClockState()
    {
        if (_disposed) return;

        bool shouldRun = !_userPaused && IsLoading && _isAttached && IsShown && _windowFocused && HasClockParticipant();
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

    private static int GetRowPosition(ViewHolder holder, int fallbackIndex)
    {
        int pos = holder.BindingAdapterPosition;
        if (pos < 0) pos = holder.LayoutPosition;
        return pos >= 0 ? pos : fallbackIndex;
    }

    public void OnAnimationUpdate(ValueAnimator animation)
    {
        if (_disposed || _activeRows.Count == 0) return;

        if (_useSharedShader && _staggerDelay == 0 && _sharedShaderDirty)
        {
            SyncSharedShader();
        }

        float progress = animation.AnimatedFraction * _animatedRange;
        _lastProgress = progress;

        bool hasSharedMatrix = _sharedShader != null && _staggerDelay == 0;
        if (hasSharedMatrix)
        {
            UpdateSharedShaderMatrix(progress);
        }

        float stagger = (float)_staggerDelay / Math.Max(_duration, 1);

        for (int r = 0; r < _activeRows.Count; r++)
        {
            var row = _activeRows[r];
            float rowProgress = stagger > 0f
                ? ShimmerMath.StaggeredProgress(progress, GetRowPosition(row.Holder, r), stagger, _animatedRange)
                : progress;

            var hosts = row.Hosts;
            for (int i = 0; i < hosts.Count; i++)
            {
                var host = hosts[i];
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
                    drawable.Progress = rowProgress;
                }
            }
        }
    }

    private readonly record struct Appearance(
        int BaseColor, int HighlightColor, float Intensity, float Dropoff,
        ShimmerShape Shape, ShimmerStyle Style, bool UseMask, bool MaskUsesBaseColor,
        float Angle, ShimmerDirection Direction, bool ReduceMotion)
    {
        public static Appearance From(ShimmerDrawable d) => new(
            d.BaseColor.ToArgb(), d.HighlightColor.ToArgb(), d.Intensity, d.Dropoff,
            d.Shape, d.Style, d.UseMask, d.MaskUsesBaseColor, d.Angle, d.ResolvedDirection, d.ReduceMotion);
    }

    private void SyncSharedShader()
    {
        _sharedShaderDirty = false;
        if (_disposed) return;

        if (!_useSharedShader || _staggerDelay > 0)
        {
            ReleaseSharedShader();
            return;
        }

        IShimmerHost? reference = null;
        for (int r = 0; r < _activeRows.Count && reference == null; r++)
        {
            var hosts = _activeRows[r].Hosts;
            for (int i = 0; i < hosts.Count; i++)
            {
                var host = hosts[i];
                if (!host.IsHostDisposed
                    && host.ShimmerDrawable.IsClockParticipant
                    && host.ShimmerDrawable.HasZeroOrigin
                    && host.HostWidth > 0
                    && host.HostHeight > 0)
                {
                    reference = host;
                    break;
                }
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
            for (int r = 0; r < _activeRows.Count; r++)
            {
                var hosts = _activeRows[r].Hosts;
                for (int i = 0; i < hosts.Count; i++)
                {
                    var host = hosts[i];
                    if (!host.IsHostDisposed) host.ShimmerDrawable.DetachSharedShader();
                }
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

        for (int r = 0; r < _activeRows.Count; r++)
        {
            var hosts = _activeRows[r].Hosts;
            for (int i = 0; i < hosts.Count; i++)
            {
                var host = hosts[i];
                if (host.IsHostDisposed) continue;
                var drawable = host.ShimmerDrawable;
                if (drawable.IsClockParticipant
                    && drawable.HasZeroOrigin
                    && host.HostWidth == _sharedWidth
                    && host.HostHeight == _sharedHeight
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

    private void ReleaseSharedShader()
    {
        for (int r = 0; r < _activeRows.Count; r++)
        {
            var hosts = _activeRows[r].Hosts;
            for (int i = 0; i < hosts.Count; i++)
            {
                var host = hosts[i];
                if (!host.IsHostDisposed) host.ShimmerDrawable.ClearSharedShader();
            }
        }
        _sharedShader?.Dispose();
        _sharedShader = null;
        _sharedMatrixIsIdentity = false;
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        _isAttached = true;
        _windowFocused = HasWindowFocus;
        UpdateClockState();
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        // Android's View.IsAttachedToWindow can still be true while OnDetachedFromWindow runs.
        _isAttached = false;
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
            _isAttached = false;

            if (_clockAnimator != null)
            {
                _clockAnimator.RemoveAllUpdateListeners();
                if (_clockAnimator.IsStarted) _clockAnimator.Cancel();
                _clockAnimator.Dispose();
                _clockAnimator = null;
            }

            ReleaseAllActiveHosts();
            _sharedMatrix.Dispose();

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

    private sealed class TrackedRow(ViewHolder holder)
    {
        public ViewHolder Holder { get; } = holder;
        public List<IShimmerHost> Hosts { get; } = new();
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
                owner.AttachPlaceholderHolder(vh);
            }
        }

        public override void OnViewDetachedFromWindow(Java.Lang.Object holder)
        {
            base.OnViewDetachedFromWindow(holder);
            if (holder is ShimmerViewHolder vh && _owner != null && _owner.TryGetTarget(out var owner))
            {
                owner.DetachPlaceholderHolder(vh);
            }
        }

        public override void OnViewRecycled(Java.Lang.Object holder)
        {
            base.OnViewRecycled(holder);
            if (holder is ShimmerViewHolder vh && _owner != null && _owner.TryGetTarget(out var owner))
            {
                owner.DetachPlaceholderHolder(vh);
            }
        }

        private sealed class ShimmerViewHolder : ViewHolder
        {
            public ShimmerViewHolder(View itemView) : base(itemView) { }
            private ShimmerViewHolder(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }
        }
    }
}
