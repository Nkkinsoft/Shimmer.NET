using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;
using ColorStateList = Android.Content.Res.ColorStateList;

namespace Shimmer.NET.Widgets;

public enum ShimmerState
{
    Loading,
    Content,
    Error
}

/// <summary>
/// A FrameLayout that automatically applies a ShimmerDrawable to its content.
/// Provides XML attribute support and a bindable IsLoading property.
/// </summary>
[Register("shimmer.net.widgets.ShimmerFrameLayout")]
public class ShimmerFrameLayout : FrameLayout
{
    private readonly ShimmerDrawable _shimmerDrawable = new ShimmerDrawable();
    private ShimmerState _state = ShimmerState.Content;
    private View? _errorView;
    private readonly Dictionary<View, ViewStates> _contentVisibilities = new();

    /// <summary>
    /// Gets the underlying ShimmerDrawable.
    /// </summary>
    public ShimmerDrawable ShimmerDrawable => _shimmerDrawable;

    /// <summary>
    /// Gets or sets the current state of the shimmer layout.
    /// Use SetState(state, animate) for professional transitions.
    /// </summary>
    public ShimmerState State
    {
        get => _state;
        set => SetState(value, true);
    }

    /// <summary>
    /// Gets or sets whether the shimmer is in a loading state.
    /// Historically kept for backward compatibility; prefer using State.
    /// </summary>
    public bool IsLoading
    {
        get => _shimmerDrawable.IsLoading;
        set => SetState(value ? ShimmerState.Loading : ShimmerState.Content, true);
    }

    private ValueAnimator? _stateAnimator;
    private StateAnimatorListener? _stateListener;
    private bool _ownsErrorView;

    /// <summary>
    /// Injects an Error View into the container.
    /// When State is set to Error, the normal content is hidden, and this view smoothly fades in.
    /// </summary>
    public void SetErrorView(View errorView)
    {
        ArgumentNullException.ThrowIfNull(errorView);
        SetErrorViewCore(errorView, ownsView: false);
    }

    private void SetErrorViewCore(View errorView, bool ownsView)
    {
        if (_errorView != null)
        {
            RemoveView(_errorView);
            if (_ownsErrorView) _errorView.Dispose();
        }
        _ownsErrorView = ownsView;
        _errorView = errorView;
        _errorView.Visibility = _state == ShimmerState.Error ? ViewStates.Visible : ViewStates.Gone;
        _errorView.Alpha = _state == ShimmerState.Error ? 1f : 0f;
        AddView(_errorView, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent, GravityFlags.Center));
    }

    /// <summary>
    /// Generates a professional Error View with a message and a retry button,
    /// then transitions the layout into the Error state.
    /// </summary>
    public void ShowError(string message, string retryText = "Retry", Action? onRetry = null)
    {
        var context = Context;
        if (context == null) return;

        var errorLayout = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        errorLayout.SetGravity(GravityFlags.Center);
        int pad = ShimmerTheme.Dp(context, 16);
        errorLayout.SetPadding(pad, pad, pad, pad);

        var contentColor = ShimmerTheme.GetErrorContentColor(context);
        int iconSize = ShimmerTheme.Dp(context, 48);
        var icon = new ImageView(context)
        {
            LayoutParameters = new LinearLayout.LayoutParams(iconSize, iconSize) { BottomMargin = ShimmerTheme.Dp(context, 8) }
        };
        // Using a standard built-in android icon, tinted to match the theme
        icon.SetImageResource(Android.Resource.Drawable.IcDialogAlert);
        icon.SetColorFilter(contentColor);

        var textView = new TextView(context)
        {
            Text = message,
            TextSize = 16f,
            Gravity = GravityFlags.Center
        };
        textView.SetTextColor(contentColor);
        textView.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = ShimmerTheme.Dp(context, 12) };

        errorLayout.AddView(icon);
        errorLayout.AddView(textView);

        if (onRetry != null)
        {
            var btn = new Button(context)
            {
                Text = retryText,
                LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            };

            // Keep the button looking sleek and clean without heavy Material dependencies
            btn.SetBackgroundColor(Color.Transparent);
            btn.SetTextColor(ShimmerTheme.GetAccentColor(context));

            btn.Click += (s, e) =>
            {
                SetState(ShimmerState.Loading, true);
                onRetry.Invoke();
            };
            errorLayout.AddView(btn);
        }

        SetErrorViewCore(errorLayout, ownsView: true);
        SetState(ShimmerState.Error, true);
    }

    /// <summary>
    /// Sets the current state with an optional cross-fade animation.
    /// </summary>
    public void SetState(ShimmerState state, bool animate = true)
    {
        if (!Enum.IsDefined(state)) throw new ArgumentOutOfRangeException(nameof(state));
        if (_state == state) return;
        var previousState = _state;
        _state = state;

        if (previousState == ShimmerState.Error && state != ShimmerState.Error)
        {
            RestoreContentVisibility();
        }

        if (_autoSkeletonEnabled)
        {
            if (previousState == ShimmerState.Loading) ExitAutoSkeleton();
            if (state == ShimmerState.Loading) EnterAutoSkeleton();
        }

        long duration = animate ? 300L : 0L;
        // Cancelling alone doesn't release the native animator; each transition below builds a
        // fresh one, so the outgoing instance must be explicitly disposed here too.
        // Listeners are removed *before* Cancel(): cancelling fires OnAnimationEnd, and for an
        // interrupted fade-to-content that would run its "IsLoading = false" callback and make a
        // quick Content -> Loading flip stop and restart the sweep.
        _stateAnimator?.RemoveAllUpdateListeners();
        _stateAnimator?.RemoveAllListeners();
        _stateAnimator?.Cancel();
        _stateAnimator?.Dispose();
        _stateListener?.Dispose();
        _stateListener = null;
        // Null it so a transition that doesn't create a new animator (animate: false) can't
        // touch the disposed peer on the next SetState.
        _stateAnimator = null;

        switch (state)
        {
            case ShimmerState.Loading:
                if (_errorView != null) _errorView.Visibility = ViewStates.Gone;

                _shimmerDrawable.IsLoading = true;
                if (animate)
                {
                    _stateListener = new StateAnimatorListener(val => _shimmerDrawable.SetAlpha(val));
                    _stateAnimator = ValueAnimator.OfInt(_shimmerDrawable.Alpha, 255);
                    _stateAnimator!.SetDuration(duration);
                    _stateAnimator.AddUpdateListener(_stateListener);
                    _stateAnimator.Start();
                }
                else
                {
                    _shimmerDrawable.SetAlpha(255);
                }
                break;

            case ShimmerState.Content:
                if (_errorView != null) _errorView.Visibility = ViewStates.Gone;

                if (animate)
                {
                    _stateListener = new StateAnimatorListener(
                        onUpdate: val => _shimmerDrawable.SetAlpha(val),
                        onEnd: () => _shimmerDrawable.IsLoading = false
                    );
                    _stateAnimator = ValueAnimator.OfInt(_shimmerDrawable.Alpha, 0);
                    _stateAnimator!.SetDuration(duration);
                    _stateAnimator.AddUpdateListener(_stateListener);
                    _stateAnimator.AddListener(_stateListener);
                    _stateAnimator.Start();
                }
                else
                {
                    _shimmerDrawable.SetAlpha(0);
                    _shimmerDrawable.IsLoading = false;
                }
                break;

            case ShimmerState.Error:
                _shimmerDrawable.IsLoading = false;
                _shimmerDrawable.SetAlpha(0);
                HideContent();

                if (_errorView != null)
                {
                    _errorView.Alpha = 0f;
                    _errorView.Visibility = ViewStates.Visible;
                    if (animate) _errorView.Animate()?.Alpha(1f)?.SetDuration(duration)?.Start();
                    else _errorView.Alpha = 1f;
                }
                break;
        }
        Invalidate();
    }

    private bool _autoSkeletonEnabled;
    private readonly Dictionary<View, SkeletonBackup> _autoSkeletonBackups = new();

    private readonly record struct SkeletonBackup(Drawable? Background, Drawable? Image, ColorStateList? TextColors, Drawable Placeholder);

    /// <summary>
    /// Turns this layout's real content into a skeleton while in the Loading state: every
    /// descendant <see cref="TextView"/> and <see cref="ImageView"/> gets a rounded placeholder
    /// background with its text/image hidden, and is restored on leaving Loading. The view tree
    /// and layout params are untouched, so bars use each view's own bounds - give text views a
    /// fixed size or placeholder text so they don't collapse while empty. Nested Shimmer widgets
    /// are left alone. Can also be turned on from XML with <c>app:shimmer_auto_skeleton="true"</c>.
    /// </summary>
    public void AutoSkeleton()
    {
        if (_autoSkeletonEnabled) return;
        _autoSkeletonEnabled = true;
        if (_state == ShimmerState.Loading) EnterAutoSkeleton();
    }

    private bool _autoSkeletonPreviousMask;
    private bool _autoSkeletonPreviousMaskBase;

    // The overlay sweep would paint its base color over the whole layout and hide the generated
    // bars, and plain mask mode drops the base color so the bars would vanish outside the
    // highlight. The skeleton therefore renders in mask mode with the base color kept: bars are
    // repainted in the shimmer colors and everything outside them stays untouched.
    private void EnterAutoSkeleton()
    {
        _autoSkeletonPreviousMask = _shimmerDrawable.UseMask;
        _autoSkeletonPreviousMaskBase = _shimmerDrawable.MaskUsesBaseColor;
        _shimmerDrawable.MaskUsesBaseColor = true;
        _shimmerDrawable.UseMask = true;
        ApplyAutoSkeleton(this);
    }

    private void ExitAutoSkeleton()
    {
        RestoreAutoSkeleton();
        _shimmerDrawable.UseMask = _autoSkeletonPreviousMask;
        _shimmerDrawable.MaskUsesBaseColor = _autoSkeletonPreviousMaskBase;
    }

    private void ApplyAutoSkeleton(ViewGroup root)
    {
        var context = Context;
        if (context == null) return;

        for (int i = 0; i < root.ChildCount; i++)
        {
            var child = root.GetChildAt(i);
            if (child == null || child == _errorView) continue;
            if (child is ShimmerFrameLayout || child is ShimmerTextView || child is ShimmerImageView) continue;

            if (child is TextView textView)
            {
                if (_autoSkeletonBackups.ContainsKey(textView)) continue;
                var placeholder = ShimmerTheme.CreateRoundedPlaceholder(context, 6f);
                _autoSkeletonBackups[textView] = new SkeletonBackup(textView.Background, null, textView.TextColors, placeholder);
                textView.Background = placeholder;
                textView.SetTextColor(Color.Transparent);
            }
            else if (child is ImageView imageView)
            {
                if (_autoSkeletonBackups.ContainsKey(imageView)) continue;
                var placeholder = ShimmerTheme.CreateRoundedPlaceholder(context, 6f);
                _autoSkeletonBackups[imageView] = new SkeletonBackup(imageView.Background, imageView.Drawable, null, placeholder);
                imageView.Background = placeholder;
                imageView.SetImageDrawable(null);
            }
            else if (child is ViewGroup group)
            {
                ApplyAutoSkeleton(group);
            }
        }
    }

    private void RestoreAutoSkeleton()
    {
        foreach (var (view, backup) in _autoSkeletonBackups)
        {
            view.Background = backup.Background;
            // The placeholder was generated per view on entering Loading; release its native
            // peer now instead of leaving one GradientDrawable per view per cycle to the GC.
            backup.Placeholder.Dispose();
            if (view is TextView textView && backup.TextColors != null)
            {
                textView.SetTextColor(backup.TextColors);
            }
            else if (view is ImageView imageView)
            {
                imageView.SetImageDrawable(backup.Image);
            }
        }
        _autoSkeletonBackups.Clear();
    }

    private void HideContent()
    {
        _contentVisibilities.Clear();
        for (int i = 0; i < ChildCount; i++)
        {
            var child = GetChildAt(i);
            if (child != null && child != _errorView)
            {
                _contentVisibilities[child] = child.Visibility;
                child.Visibility = ViewStates.Gone;
            }
        }
    }

    private void RestoreContentVisibility()
    {
        for (int i = 0; i < ChildCount; i++)
        {
            var child = GetChildAt(i);
            if (child != null && child != _errorView && _contentVisibilities.TryGetValue(child, out var visibility))
            {
                child.Visibility = visibility;
            }
        }
        _contentVisibilities.Clear();
    }

    public override void OnViewAdded(View? child)
    {
        base.OnViewAdded(child);
        if (child != null && child != _errorView && _state == ShimmerState.Error)
        {
            _contentVisibilities[child] = child.Visibility;
            child.Visibility = ViewStates.Gone;
        }
    }

    public override void OnViewRemoved(View? child)
    {
        base.OnViewRemoved(child);
        if (child != null) _contentVisibilities.Remove(child);
    }

    private class StateAnimatorListener : AnimatorListenerAdapter, ValueAnimator.IAnimatorUpdateListener
    {
        private readonly Action<int>? _onUpdate;
        private readonly Action? _onEnd;

        public StateAnimatorListener(Action<int>? onUpdate = null, Action? onEnd = null)
        {
            _onUpdate = onUpdate;
            _onEnd = onEnd;
        }

        public void OnAnimationUpdate(ValueAnimator animation)
        {
            _onUpdate?.Invoke((int)animation.AnimatedValue!);
        }

        public override void OnAnimationEnd(Animator? animation)
        {
            _onEnd?.Invoke();
        }
    }

    public ShimmerFrameLayout(Context context) : base(context)
    {
        Init(null);
    }

    public ShimmerFrameLayout(Context context, IAttributeSet attrs) : base(context, attrs)
    {
        Init(attrs);
    }

    public ShimmerFrameLayout(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
    {
        Init(attrs);
    }

    // Required so the .NET-for-Android runtime can activate a managed peer for an existing
    // Java-side instance (e.g. XML layout inflation calls the Java constructor directly, which
    // then needs to marshal back to this managed type via this constructor). Without it,
    // inflation fails with "Could not activate JNI Handle ... as managed type".
    protected ShimmerFrameLayout(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    // Base-draw callback cached once instead of allocating a closure on every frame.
    private Action<Canvas>? _drawBase;
    private bool _userPaused;

    // Drives the animator from this view's *effective* visibility. OnVisibilityChanged reports
    // the visibility of whichever ancestor changed, not of this view, and attach/focus events
    // used to start the sweep unconditionally - so a placeholder hidden with Gone (but left in
    // the Loading state, as apps commonly do) kept a 60fps animator alive for nothing; with one
    // in every RecyclerView row that was a steady UI-thread drain.
    private void SyncHostVisible() =>
        _shimmerDrawable.HostVisible = !_userPaused && IsAttachedToWindow && IsShown && _windowFocused;

    // Last focus state reported to OnWindowFocusChanged (seeded on attach).
    private bool _windowFocused;

    private void Init(IAttributeSet? attrs)
    {
        SetWillNotDraw(false);
        _shimmerDrawable.SetCallback(this);
        // Not attached yet: keep XML is_loading/auto_start from starting an animator until shown.
        _shimmerDrawable.HostVisible = false;

        var cfg = ShimmerAttributeReader.Read(Context!, attrs);

        _shimmerDrawable.ApplyInitialAttributes(
            cfg.BaseColor, cfg.HighlightColor,
            cfg.Angle, cfg.Duration, cfg.RepeatDelay, cfg.RepeatCount, cfg.RepeatMode,
            cfg.Intensity, cfg.Dropoff,
            cfg.Direction, cfg.Shape,
            cfg.UseMask, cfg.MaskUsesBaseColor, cfg.IsLoading, cfg.AutoStart, cfg.ReduceMotion);

        _state = cfg.IsLoading ? ShimmerState.Loading : ShimmerState.Content;
        _autoSkeletonFromXml = cfg.AutoSkeleton;
    }

    // shimmer_auto_skeleton: XML children are added after the constructor runs, so the skeleton
    // is applied once inflation has finished rather than in Init().
    private bool _autoSkeletonFromXml;

    protected override void OnFinishInflate()
    {
        base.OnFinishInflate();
        if (_autoSkeletonFromXml) AutoSkeleton();
    }

    /// <summary>
    /// Temporarily stops the shimmer sweep without changing <see cref="State"/>.
    /// Call from Activity/Fragment lifecycle callbacks (e.g. <c>OnPause</c>) to save CPU
    /// while the screen isn't visible; the placeholder content stays in place.
    /// </summary>
    public void Pause()
    {
        _userPaused = true;
        SyncHostVisible();
    }

    /// <summary>
    /// Resumes a sweep previously stopped by <see cref="Pause"/>, if still in the
    /// <see cref="ShimmerState.Loading"/> state. Call from Activity/Fragment <c>OnResume</c>.
    /// </summary>
    public void Resume()
    {
        _userPaused = false;
        SyncHostVisible();
    }

    protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
    {
        base.OnLayout(changed, left, top, right, bottom);
        _shimmerDrawable.SetBounds(0, 0, Width, Height);
    }

    // Cached from OnScrollChanged so Draw() doesn't read ScrollX/ScrollY over JNI every frame.
    private int _scrollX;
    private int _scrollY;

    protected override void OnScrollChanged(int l, int t, int oldl, int oldt)
    {
        base.OnScrollChanged(l, t, oldl, oldt);
        _scrollX = l;
        _scrollY = t;
    }

    // Feeds the resolved layout direction to the drawable so StartToEnd/EndToStart follow RTL.
    public override void OnRtlPropertiesChanged(Android.Views.LayoutDirection layoutDirection)
    {
        base.OnRtlPropertiesChanged(layoutDirection);
        _shimmerDrawable.SetLayoutDirection(layoutDirection);
    }

    protected override bool VerifyDrawable(Drawable who)
    {
        return who == _shimmerDrawable || base.VerifyDrawable(who);
    }

    public override void Draw(Canvas? canvas)
    {
        if (canvas == null) return;
        ShimmerCompositing.Draw(this, canvas, _shimmerDrawable, _drawBase ??= c => base.Draw(c), _scrollX, _scrollY);
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        _windowFocused = HasWindowFocus;
        SyncHostVisible();
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _shimmerDrawable.HostVisible = false;
    }

    /// <summary>
    /// Automatically pauses the sweep when the view (or an ancestor) becomes invisible/gone —
    /// e.g. the host Activity is backgrounded, or the layout sits behind a ViewPager page —
    /// and resumes it when visible again, without disturbing <see cref="State"/>.
    /// </summary>
    protected override void OnVisibilityChanged(View changedView, ViewStates visibility)
    {
        base.OnVisibilityChanged(changedView, visibility);
        SyncHostVisible();
    }

    /// <summary>
    /// Pauses the sweep while the window doesn't have focus (app backgrounded, dialog or
    /// notification shade on top) even though the view is still attached.
    /// </summary>
    public override void OnWindowFocusChanged(bool hasWindowFocus)
    {
        base.OnWindowFocusChanged(hasWindowFocus);
        _windowFocused = hasWindowFocus;
        SyncHostVisible();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stateAnimator?.RemoveAllUpdateListeners();
            _stateAnimator?.RemoveAllListeners();
            _stateAnimator?.Cancel();
            _stateAnimator?.Dispose();
            _stateAnimator = null;
            _stateListener?.Dispose();
            _stateListener = null;
            if (_ownsErrorView) _errorView?.Dispose();
            _errorView = null;
            _contentVisibilities.Clear();
            _autoSkeletonBackups.Clear();
            _shimmerDrawable.SetCallback(null);
            _shimmerDrawable.Dispose();
        }
        base.Dispose(disposing);
    }
}
