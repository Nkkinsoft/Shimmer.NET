using System.Runtime.CompilerServices;
using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Util;
using Android.Views;
using AndroidX.RecyclerView.Widget;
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
/// Configuration options for <see cref="ShimmerFrameLayout.AutoSkeleton(ShimmerSkeletonOptions)"/>.
/// </summary>
public sealed class ShimmerSkeletonOptions
{
    /// <summary>Corner radius in dp applied to generated rectangular skeleton placeholders. Defaults to 6dp.</summary>
    public float CornerRadiusDp { get; set; } = 6f;

    /// <summary>Optional explicit placeholder color. When null, uses the theme-aware placeholder color.</summary>
    public Color? PlaceholderColor { get; set; }

    /// <summary>When true, square <see cref="ImageView"/> descendants receive circular (oval) skeleton placeholders.</summary>
    public bool CircleForSquareImages { get; set; }

    /// <summary>
    /// When true, multi-line <see cref="TextView"/> descendants render stacked rounded lines with a
    /// shorter final line instead of a single solid block.
    /// </summary>
    public bool MultiLineTextPlaceholders { get; set; }

    /// <summary>Relative width (0.1 to 1.0) of the final line when <see cref="MultiLineTextPlaceholders"/> is enabled.</summary>
    public float LastLineWidthFraction { get; set; } = 0.6f;
}

/// <summary>
/// A FrameLayout that automatically applies a ShimmerDrawable to its content.
/// Provides XML attribute support and a bindable IsLoading property.
/// </summary>
[Register("shimmer.net.widgets.ShimmerFrameLayout")]
public class ShimmerFrameLayout : FrameLayout, IShimmerHost
{
    private static readonly ShimmerSkeletonOptions DefaultSkeletonOptions = new();
    private static readonly ConditionalWeakTable<View, object> AutoSkeletonSkipViews = new();
    private static readonly object SkipSentinel = new();

    private readonly ShimmerDrawable _shimmerDrawable = new ShimmerDrawable();
    private ShimmerState _state = ShimmerState.Content;
    private View? _errorView;
    private readonly Dictionary<View, ViewStates> _contentVisibilities = new();
    private bool _disposed;

    /// <summary>
    /// Gets the underlying ShimmerDrawable.
    /// </summary>
    public ShimmerDrawable ShimmerDrawable => _shimmerDrawable;

    int IShimmerHost.HostWidth => Width;
    int IShimmerHost.HostHeight => Height;
    bool IShimmerHost.IsHostDisposed => _disposed;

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
    /// Marks or unmarks a descendant <see cref="View"/> to be ignored by <see cref="AutoSkeleton()"/>
    /// (along with its subtree if it is a <see cref="ViewGroup"/>).
    /// </summary>
    public static void SetAutoSkeletonSkip(View view, bool skip)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (skip) AutoSkeletonSkipViews.AddOrUpdate(view, SkipSentinel);
        else AutoSkeletonSkipViews.Remove(view);
    }

    /// <summary>
    /// Returns whether <paramref name="view"/> is marked to be skipped by <see cref="AutoSkeleton()"/>.
    /// </summary>
    public static bool IsAutoSkeletonSkipped(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return AutoSkeletonSkipViews.TryGetValue(view, out _);
    }

    /// <summary>
    /// Applies a curated <see cref="ShimmerPalette"/> adapted to the current light or dark theme.
    /// </summary>
    public void ApplyPalette(ShimmerPalette palette)
    {
        var context = Context;
        if (context == null || _disposed) return;
        _shimmerDrawable.ApplyPalette(palette, ShimmerTheme.IsDarkMode(context));
    }

    /// <summary>
    /// Applies Material 3 surface container colors (<c>colorSurfaceContainer</c> /
    /// <c>colorSurfaceContainerHighest</c>) from the host theme if available.
    /// Returns <see langword="true"/> when Material 3 tokens were resolved and applied.
    /// </summary>
    public bool ApplyMaterial3Colors()
    {
        var context = Context;
        if (context == null || _disposed) return false;
        if (!ShimmerTheme.TryResolveMaterial3Colors(context, out var baseColor, out var highlightColor))
            return false;

        _shimmerDrawable.SetColors(baseColor, highlightColor);
        return true;
    }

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
        if (_disposed) return;

        if (_errorView != null)
        {
            _errorView.Animate()?.Cancel();
            RemoveView(_errorView);
            if (_ownsErrorView) DisposeOwnedErrorView(_errorView);
        }

        if (errorView.Parent is ViewGroup existingParent)
        {
            existingParent.RemoveView(errorView);
        }

        _ownsErrorView = ownsView;
        _errorView = errorView;
        _errorView.Visibility = _state == ShimmerState.Error ? ViewStates.Visible : ViewStates.Gone;
        _errorView.Alpha = _state == ShimmerState.Error ? 1f : 0f;
        AddView(_errorView, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent, GravityFlags.Center));
    }

    private static void DisposeOwnedErrorView(View view)
    {
        if (view is ViewGroup group)
        {
            for (int i = group.ChildCount - 1; i >= 0; i--)
            {
                var child = group.GetChildAt(i);
                group.RemoveViewAt(i);
                if (child != null) DisposeOwnedErrorView(child);
            }
        }
        view.Dispose();
    }

    /// <summary>
    /// Generates a professional Error View with a message and a retry button,
    /// then transitions the layout into the Error state.
    /// </summary>
    public void ShowError(string message, string retryText = "Retry", Action? onRetry = null)
        => ShowError(message, retryText, Android.Resource.Drawable.IcDialogAlert, onRetry);

    /// <summary>
    /// Generates a professional Error View with a custom icon resource, message, and optional retry
    /// button, then transitions the layout into the Error state.
    /// </summary>
    public void ShowError(string message, string retryText, int iconResId, Action? onRetry = null)
    {
        var context = Context;
        if (context == null || _disposed) return;

        var errorLayout = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        errorLayout.SetGravity(GravityFlags.Center);
        int pad = ShimmerTheme.Dp(context, 16);
        errorLayout.SetPadding(pad, pad, pad, pad);

        var contentColor = ShimmerTheme.GetErrorContentColor(context);
        if (iconResId != 0)
        {
            int iconSize = ShimmerTheme.Dp(context, 48);
            var icon = new ImageView(context)
            {
                LayoutParameters = new LinearLayout.LayoutParams(iconSize, iconSize) { BottomMargin = ShimmerTheme.Dp(context, 8) }
            };
            icon.SetImageResource(iconResId);
            icon.SetColorFilter(contentColor);
            errorLayout.AddView(icon);
        }

        var textView = new TextView(context)
        {
            Text = message,
            TextSize = 16f,
            Gravity = GravityFlags.Center
        };
        textView.SetTextColor(contentColor);
        textView.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = ShimmerTheme.Dp(context, 12) };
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
        if (_disposed || _state == state) return;
        var previousState = _state;
        _state = state;

        if (previousState == ShimmerState.Error && state != ShimmerState.Error)
        {
            _errorView?.Animate()?.Cancel();
            RestoreContentVisibility();
        }

        long duration = animate ? 300L : 0L;
        // Cancelling alone doesn't release the native animator; each transition below builds a
        // fresh one, so the outgoing instance must be explicitly disposed here too.
        // Listeners are removed *before* Cancel(): cancelling fires OnAnimationEnd, and for an
        // interrupted fade-to-content that would run its "IsLoading = false" callback and make a
        // quick Content -> Loading flip stop and restart the sweep.
        ClearStateAnimator();

        switch (state)
        {
            case ShimmerState.Loading:
                if (_errorView != null) _errorView.Visibility = ViewStates.Gone;

                if (_autoSkeletonEnabled && !_autoSkeletonActive)
                {
                    EnterAutoSkeleton();
                }

                // If the shimmer was not currently visible (e.g. first Content -> Loading switch),
                // start the fade-in from 0 instead of the drawable's initial default alpha of 255.
                int currentAlpha = _shimmerDrawable.IsLoading ? _shimmerDrawable.Alpha : 0;
                _shimmerDrawable.IsLoading = true;
                if (animate && currentAlpha < 255)
                {
                    _shimmerDrawable.SetAlpha(currentAlpha);
                    StartAlphaTransition(currentAlpha, 255, duration, onEnd: null);
                }
                else
                {
                    _shimmerDrawable.SetAlpha(255);
                }
                break;

            case ShimmerState.Content:
                if (_errorView != null) _errorView.Visibility = ViewStates.Gone;

                int fromAlpha = _shimmerDrawable.Alpha;
                if (animate && fromAlpha > 0 && _shimmerDrawable.IsLoading)
                {
                    StartAlphaTransition(fromAlpha, 0, duration, onEnd: () =>
                    {
                        if (_disposed || _state != ShimmerState.Content) return;
                        if (_autoSkeletonActive) ExitAutoSkeleton();
                        _shimmerDrawable.IsLoading = false;
                    });
                }
                else
                {
                    if (_autoSkeletonActive) ExitAutoSkeleton();
                    _shimmerDrawable.SetAlpha(0);
                    _shimmerDrawable.IsLoading = false;
                }
                break;

            case ShimmerState.Error:
                if (_autoSkeletonActive) ExitAutoSkeleton();
                _shimmerDrawable.IsLoading = false;
                _shimmerDrawable.SetAlpha(0);
                HideContent();

                if (_errorView != null)
                {
                    _errorView.Animate()?.Cancel();
                    _errorView.Alpha = 0f;
                    _errorView.Visibility = ViewStates.Visible;
                    if (animate) _errorView.Animate()?.Alpha(1f)?.SetDuration(duration)?.Start();
                    else _errorView.Alpha = 1f;
                }
                break;
        }
        Invalidate();
    }

    private void StartAlphaTransition(int startAlpha, int endAlpha, long duration, Action? onEnd)
    {
        _stateListener = new StateAnimatorListener(
            startAlpha,
            endAlpha,
            onUpdate: val => _shimmerDrawable.SetAlpha(val),
            onEnd: onEnd);
        _stateAnimator = ValueAnimator.OfFloat(0f, 1f);
        _stateAnimator!.SetDuration(duration);
        _stateAnimator.AddUpdateListener(_stateListener);
        if (onEnd != null) _stateAnimator.AddListener(_stateListener);
        _stateAnimator.Start();
    }

    private void ClearStateAnimator()
    {
        if (_stateAnimator != null)
        {
            _stateAnimator.RemoveAllUpdateListeners();
            _stateAnimator.RemoveAllListeners();
            _stateAnimator.Cancel();
            _stateAnimator.Dispose();
            _stateAnimator = null;
        }

        _stateListener?.Dispose();
        _stateListener = null;
    }

    private bool _autoSkeletonEnabled;
    private bool _autoSkeletonActive;
    private SkeletonConfig _autoSkeletonConfig = SkeletonConfig.From(DefaultSkeletonOptions);
    private readonly Dictionary<View, SkeletonBackup> _autoSkeletonBackups = new();

    private readonly record struct SkeletonConfig(
        float CornerRadiusDp,
        Color? PlaceholderColor,
        bool CircleForSquareImages,
        bool MultiLineTextPlaceholders,
        float LastLineWidthFraction)
    {
        public static SkeletonConfig From(ShimmerSkeletonOptions options) => new(
            options.CornerRadiusDp,
            options.PlaceholderColor,
            options.CircleForSquareImages,
            options.MultiLineTextPlaceholders,
            ShimmerMath.ClampLastLineWidthFraction(options.LastLineWidthFraction));
    }

    private readonly record struct SkeletonBackup(
        Drawable? Background,
        Drawable? Image,
        ColorStateList? TextColors,
        ColorStateList? HintTextColors,
        Drawable?[]? CompoundDrawables,
        bool CompoundDrawablesAreRelative,
        Drawable Placeholder);

    /// <summary>
    /// Turns this layout's real content into a skeleton while in the Loading state: every
    /// descendant <see cref="TextView"/> and <see cref="ImageView"/> gets a rounded placeholder
    /// background with its text/image hidden, and is restored on leaving Loading. The view tree
    /// and layout params are untouched, so bars use each view's own bounds - give text views a
    /// fixed size or placeholder text so they don't collapse while empty. Nested Shimmer widgets
    /// are left alone. Can also be turned on from XML with <c>app:shimmer_auto_skeleton="true"</c>.
    /// </summary>
    public void AutoSkeleton() => AutoSkeleton(DefaultSkeletonOptions);

    /// <summary>
    /// Turns this layout's real content into a skeleton while in the Loading state using custom
    /// <paramref name="options"/> (corner radius, placeholder color, circular square images, and
    /// multi-line text placeholders).
    /// </summary>
    public void AutoSkeleton(ShimmerSkeletonOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!float.IsFinite(options.CornerRadiusDp) || options.CornerRadiusDp < 0f)
            throw new ArgumentOutOfRangeException(nameof(options));

        var snapshot = SkeletonConfig.From(options);
        bool optionsChanged = _autoSkeletonConfig != snapshot;
        _autoSkeletonConfig = snapshot;
        if (_autoSkeletonEnabled && !optionsChanged) return;

        _autoSkeletonEnabled = true;
        if (_state == ShimmerState.Loading)
        {
            if (_autoSkeletonActive)
            {
                RestoreAutoSkeleton();
                ApplyAutoSkeleton(this);
            }
            else
            {
                EnterAutoSkeleton();
            }
        }
    }

    /// <summary>
    /// Disables automatic skeleton generation and immediately restores any active skeleton
    /// placeholders back to the real views.
    /// </summary>
    public void DisableAutoSkeleton()
    {
        if (_disposed) return;
        _autoSkeletonEnabled = false;
        if (_autoSkeletonActive)
        {
            ExitAutoSkeleton();
        }
    }

    private bool _autoSkeletonPreviousMask;
    private bool _autoSkeletonPreviousMaskBase;

    // The overlay sweep would paint its base color over the whole layout and hide the generated
    // bars, and plain mask mode drops the base color so the bars would vanish outside the
    // highlight. The skeleton therefore renders in mask mode with the base color kept: bars are
    // repainted in the shimmer colors and everything outside them stays untouched.
    private void EnterAutoSkeleton()
    {
        if (_autoSkeletonActive) return;
        _autoSkeletonActive = true;
        _autoSkeletonPreviousMask = _shimmerDrawable.UseMask;
        _autoSkeletonPreviousMaskBase = _shimmerDrawable.MaskUsesBaseColor;
        _shimmerDrawable.SetMaskOptions(useMask: true, maskUsesBaseColor: true);
        ApplyAutoSkeleton(this);
    }

    private void ExitAutoSkeleton()
    {
        if (!_autoSkeletonActive) return;
        _autoSkeletonActive = false;
        RestoreAutoSkeleton();
        _shimmerDrawable.SetMaskOptions(_autoSkeletonPreviousMask, _autoSkeletonPreviousMaskBase);
    }

    private void ApplyAutoSkeleton(ViewGroup root)
    {
        var context = Context;
        if (context == null) return;

        var config = _autoSkeletonConfig;
        Color placeholderColor = config.PlaceholderColor ?? ShimmerTheme.GetPlaceholderColor(context);
        float cornerRadiusPx = ShimmerTheme.Dp(context, config.CornerRadiusDp);
        ApplyAutoSkeletonCore(root, placeholderColor, cornerRadiusPx, config);
    }

    private void ApplyAutoSkeletonCore(ViewGroup root, Color placeholderColor, float cornerRadiusPx, SkeletonConfig config)
    {
        for (int i = 0; i < root.ChildCount; i++)
        {
            var child = root.GetChildAt(i);
            if (child == null || child == _errorView || IsAutoSkeletonSkipped(child)) continue;
            if (child is IShimmerHost || child is ShimmerGroup || child is RecyclerView) continue;

            if (child is TextView textView)
            {
                if (_autoSkeletonBackups.ContainsKey(textView)) continue;

                Drawable placeholder = CreateTextPlaceholder(textView, placeholderColor, cornerRadiusPx, config);
                var relative = textView.GetCompoundDrawablesRelative();
                bool useRelative = relative is { Length: 4 } && (relative[0] != null || relative[2] != null);
                Drawable?[]? compoundToSave = null;
                if (useRelative)
                {
                    compoundToSave = relative;
                }
                else
                {
                    var absolute = textView.GetCompoundDrawables();
                    if (absolute is { Length: 4 } && (absolute[0] != null || absolute[1] != null || absolute[2] != null || absolute[3] != null))
                    {
                        compoundToSave = absolute;
                    }
                }

                _autoSkeletonBackups[textView] = new SkeletonBackup(
                    textView.Background,
                    null,
                    textView.TextColors,
                    textView.HintTextColors,
                    compoundToSave,
                    useRelative,
                    placeholder);

                textView.Background = placeholder;
                textView.SetTextColor(Color.Transparent);
                textView.SetHintTextColor(Color.Transparent);
                if (compoundToSave != null)
                {
                    if (useRelative) textView.SetCompoundDrawablesRelative(null, null, null, null);
                    else textView.SetCompoundDrawables(null, null, null, null);
                }
            }
            else if (child is ImageView imageView)
            {
                if (_autoSkeletonBackups.ContainsKey(imageView)) continue;

                Drawable placeholder = CreateImagePlaceholder(imageView, placeholderColor, cornerRadiusPx, config);
                _autoSkeletonBackups[imageView] = new SkeletonBackup(
                    imageView.Background,
                    imageView.Drawable,
                    null,
                    null,
                    null,
                    false,
                    placeholder);

                imageView.Background = placeholder;
                imageView.SetImageDrawable(null);
            }
            else if (child is ViewGroup group)
            {
                ApplyAutoSkeletonCore(group, placeholderColor, cornerRadiusPx, config);
            }
        }
    }

    private static Drawable CreateTextPlaceholder(TextView textView, Color placeholderColor, float cornerRadiusPx, SkeletonConfig config)
    {
        if (config.MultiLineTextPlaceholders)
        {
            int lines = InferTextLineCount(textView);
            if (lines > 1)
            {
                return new MultiLineSkeletonDrawable(
                    placeholderColor,
                    lines,
                    cornerRadiusPx,
                    textView.TextSize,
                    config.LastLineWidthFraction);
            }
        }

        return ShimmerTheme.CreateRoundedPlaceholder(placeholderColor, cornerRadiusPx);
    }

    private static int InferTextLineCount(TextView textView)
    {
        if (textView.LineCount > 1) return Math.Min(textView.LineCount, 8);
        if (textView.MinLines > 1) return Math.Min(textView.MinLines, 8);
        int maxLines = textView.MaxLines;
        if (maxLines > 1 && maxLines <= 8) return maxLines;
        return 1;
    }

    private static GradientDrawable CreateImagePlaceholder(ImageView imageView, Color placeholderColor, float cornerRadiusPx, SkeletonConfig config)
    {
        bool isCircle = false;
        if (config.CircleForSquareImages)
        {
            if (imageView.Width > 0 && imageView.Width == imageView.Height)
            {
                isCircle = true;
            }
            else if (imageView.LayoutParameters is { Width: > 0, Height: > 0 } lp && lp.Width == lp.Height)
            {
                isCircle = true;
            }
        }

        var drawable = new GradientDrawable();
        drawable.SetShape(isCircle ? ShapeType.Oval : ShapeType.Rectangle);
        drawable.SetColor(placeholderColor);
        if (!isCircle && cornerRadiusPx > 0f)
        {
            drawable.SetCornerRadius(cornerRadiusPx);
        }
        return drawable;
    }

    private void RestoreAutoSkeleton()
    {
        foreach (var (view, backup) in _autoSkeletonBackups)
        {
            RestoreAutoSkeletonView(view, backup);
        }
        _autoSkeletonBackups.Clear();
    }

    private static void RestoreAutoSkeletonView(View view, SkeletonBackup backup)
    {
        if (ReferenceEquals(view.Background, backup.Placeholder))
        {
            view.Background = backup.Background;
        }
        // The placeholder was generated per view on entering Loading; release its native
        // peer now instead of leaving one Drawable per view per cycle to the GC.
        backup.Placeholder.Dispose();

        if (view is TextView textView)
        {
            if (backup.TextColors != null && textView.CurrentTextColor == 0)
            {
                textView.SetTextColor(backup.TextColors);
            }
            if (backup.HintTextColors != null && textView.CurrentHintTextColor == 0)
            {
                textView.SetHintTextColor(backup.HintTextColors);
            }
            if (backup.CompoundDrawables is { Length: 4 } d)
            {
                var current = backup.CompoundDrawablesAreRelative
                    ? textView.GetCompoundDrawablesRelative()
                    : textView.GetCompoundDrawables();
                bool stillEmpty = current == null || (current[0] == null && current[1] == null && current[2] == null && current[3] == null);
                if (stillEmpty)
                {
                    if (backup.CompoundDrawablesAreRelative)
                        textView.SetCompoundDrawablesRelative(d[0], d[1], d[2], d[3]);
                    else
                        textView.SetCompoundDrawables(d[0], d[1], d[2], d[3]);
                }
            }
        }
        else if (view is ImageView imageView)
        {
            if (imageView.Drawable == null)
            {
                imageView.SetImageDrawable(backup.Image);
            }
        }
    }

    private void ReleaseRemovedAutoSkeletonSubtree(View view)
    {
        if (_autoSkeletonBackups.Remove(view, out var backup))
        {
            RestoreAutoSkeletonView(view, backup);
        }
        if (view is ViewGroup group)
        {
            for (int i = 0; i < group.ChildCount; i++)
            {
                var child = group.GetChildAt(i);
                if (child != null) ReleaseRemovedAutoSkeletonSubtree(child);
            }
        }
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
        if (child != null)
        {
            _contentVisibilities.Remove(child);
            if (_autoSkeletonBackups.Count > 0)
            {
                ReleaseRemovedAutoSkeletonSubtree(child);
            }
        }
    }

    private sealed class StateAnimatorListener : AnimatorListenerAdapter, ValueAnimator.IAnimatorUpdateListener
    {
        private readonly int _startAlpha;
        private readonly int _endAlpha;
        private readonly Action<int>? _onUpdate;
        private readonly Action? _onEnd;

        public StateAnimatorListener(int startAlpha, int endAlpha, Action<int>? onUpdate = null, Action? onEnd = null)
        {
            _startAlpha = startAlpha;
            _endAlpha = endAlpha;
            _onUpdate = onUpdate;
            _onEnd = onEnd;
        }

        private StateAnimatorListener(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        public void OnAnimationUpdate(ValueAnimator animation)
        {
            // Compute alpha directly from AnimatedFraction to avoid boxing Java.Lang.Integer every frame.
            int alpha = _startAlpha + (int)MathF.Round((_endAlpha - _startAlpha) * animation.AnimatedFraction);
            _onUpdate?.Invoke(ShimmerMath.ClampAlpha(alpha));
        }

        public override void OnAnimationEnd(Animator? animation)
        {
            _onEnd?.Invoke();
        }
    }

    public ShimmerFrameLayout(Context context) : base(context)
    {
        Init(null, 0);
    }

    public ShimmerFrameLayout(Context context, IAttributeSet attrs) : base(context, attrs)
    {
        Init(attrs, 0);
    }

    public ShimmerFrameLayout(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
    {
        Init(attrs, defStyleAttr);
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
    private void SyncHostVisible()
    {
        if (_disposed) return;
        _shimmerDrawable.HostVisible = !_userPaused && IsAttachedToWindow && IsShown && _windowFocused;
    }

    // Last focus state reported to OnWindowFocusChanged (seeded on attach).
    private bool _windowFocused;

    private void Init(IAttributeSet? attrs, int defStyleAttr)
    {
        SetWillNotDraw(false);
        _shimmerDrawable.SetCallback(this);
        // Not attached yet: keep XML is_loading/auto_start from starting an animator until shown.
        _shimmerDrawable.HostVisible = false;

        var cfg = ShimmerAttributeReader.Read(Context!, attrs, defStyleAttr);

        _shimmerDrawable.ApplyInitialAttributes(
            cfg.BaseColor, cfg.HighlightColor,
            cfg.Angle, cfg.Duration, cfg.RepeatDelay, cfg.RepeatCount, cfg.RepeatMode,
            cfg.Intensity, cfg.Dropoff,
            cfg.Direction, cfg.Shape, cfg.Style,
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

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (!_disposed) _shimmerDrawable.SetBounds(0, 0, w, h);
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
        if (!_disposed) _shimmerDrawable.SetLayoutDirection(layoutDirection);
    }

    protected override bool VerifyDrawable(Drawable who)
    {
        return who == _shimmerDrawable || base.VerifyDrawable(who);
    }

    public override void Draw(Canvas? canvas)
    {
        if (canvas == null) return;
        if (_disposed)
        {
            base.Draw(canvas);
            return;
        }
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
        if (!_disposed) _shimmerDrawable.HostVisible = false;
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
        if (disposing && !_disposed)
        {
            _disposed = true;
            ClearStateAnimator();

            if (_errorView != null)
            {
                _errorView.Animate()?.Cancel();
                if (_ownsErrorView) DisposeOwnedErrorView(_errorView);
                _errorView = null;
            }

            foreach (var (_, backup) in _autoSkeletonBackups)
            {
                backup.Placeholder.Dispose();
            }
            _autoSkeletonBackups.Clear();
            _autoSkeletonActive = false;
            _contentVisibilities.Clear();

            _shimmerDrawable.SetCallback(null);
            _shimmerDrawable.Dispose();
        }
        base.Dispose(disposing);
    }
}
