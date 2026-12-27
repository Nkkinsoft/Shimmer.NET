using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Provider;
using Android.Runtime;
using Android.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Shimmer.NET.Drawables;
using Shimmer.NET.Widgets;
using MauiColor = Microsoft.Maui.Graphics.Color;

namespace Shimmer.NET.Maui.Handlers;

/// <summary>Maps MAUI bindable settings to a native Android ShimmerFrameLayout.</summary>
public sealed class AndroidSkeletonHandler : ViewHandler<SkeletonView, ShimmerFrameLayout>
{
    /// <summary>Property map; all rendering/animation is native after values are mapped.</summary>
    public static readonly IPropertyMapper<SkeletonView, AndroidSkeletonHandler> Mapper =
        new PropertyMapper<SkeletonView, AndroidSkeletonHandler>(ViewHandler.ViewMapper)
        {
            // Native rounded background is owned by the control, not by MAUI's Background map.
            [nameof(IView.Background)] = static (_, _) => { },
            [nameof(SkeletonView.BaseColor)] = MapAppearance,
            [nameof(SkeletonView.HighlightColor)] = MapAppearance,
            [nameof(SkeletonView.Palette)] = MapAppearance,
            [nameof(SkeletonView.CornerRadius)] = MapRadius,
            [nameof(SkeletonView.DurationMilliseconds)] = MapDuration,
            [nameof(SkeletonView.Direction)] = MapDirection,
            [nameof(SkeletonView.AnimationStyle)] = MapStyle,
            [nameof(SkeletonView.IsLoading)] = MapMotion,
            [nameof(SkeletonView.ReduceMotion)] = MapMotion,
        };

    /// <summary>Creates a handler using the default property map.</summary>
    public AndroidSkeletonHandler() : base(Mapper) { }

    /// <inheritdoc/>
    protected override ShimmerFrameLayout CreatePlatformView() => new NativeSkeleton(Context);

    /// <inheritdoc/>
    protected override void ConnectHandler(ShimmerFrameLayout platformView)
    {
        base.ConnectHandler(platformView);
        ((NativeSkeleton)platformView).SetConnected(true);
    }

    /// <inheritdoc/>
    protected override void DisconnectHandler(ShimmerFrameLayout platformView)
    {
        ((NativeSkeleton)platformView).SetConnected(false);
        base.DisconnectHandler(platformView);
    }

    private static void MapAppearance(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetAppearance(view.Palette, view.BaseColor, view.HighlightColor);

    private static void MapRadius(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetRadius(view.CornerRadius);

    private static void MapDuration(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Duration = view.DurationMilliseconds;

    private static void MapDirection(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Direction = view.Direction;

    private static void MapStyle(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Style = view.AnimationStyle;

    private static void MapMotion(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetMotion(view.IsLoading, view.ReduceMotion);

    // A single clipped rounded rectangle needs no child traversal, bitmap, or SaveLayer mask.
    // Native lifecycle in ShimmerFrameLayout handles visibility, attach/detach and window focus.
    private sealed class NativeSkeleton : ShimmerFrameLayout
    {
        private readonly GradientDrawable _background = new();
        private ShimmerPalette _palette = ShimmerPalette.Neutral;
        private MauiColor? _baseColor;
        private MauiColor? _highlightColor;
        private double _radius = 8;
        private bool _connected, _loading, _forceReducedMotion, _disposed;

        internal NativeSkeleton(Context context) : base(context) => Initialize();

        // Android may reactivate a managed peer for a Java instance after collection.
        private NativeSkeleton(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
            => Initialize();

        private void Initialize()
        {
            ShimmerDrawable.SetCallback(this);
            ShimmerDrawable.HostVisible = false;
            Background = _background;
            ClipToOutline = true;
            ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
            Focusable = false;
            Clickable = false;
            ShimmerDrawable.UseMask = false;
            ShimmerDrawable.Direction = ShimmerDirection.StartToEnd;
            ApplyAppearance();
            SetRadius(_radius);
            Pause();
        }

        internal void SetConnected(bool connected)
        {
            _connected = connected;
            RefreshMotion();
        }

        internal void SetAppearance(ShimmerPalette palette, MauiColor? baseColor, MauiColor? highlightColor)
        {
            if (_palette == palette && Equals(_baseColor, baseColor) && Equals(_highlightColor, highlightColor))
                return;
            _palette = palette;
            _baseColor = baseColor;
            _highlightColor = highlightColor;
            ApplyAppearance();
        }

        private void ApplyAppearance()
        {
            if (_disposed) return;
            var uiMode = Context?.Resources?.Configuration?.UiMode ?? 0;
            ShimmerDrawable.ApplyPalette(_palette, (uiMode & UiMode.NightMask) == UiMode.NightYes);
            if (_baseColor is not null) ShimmerDrawable.BaseColor = _baseColor.ToPlatform();
            if (_highlightColor is not null) ShimmerDrawable.HighlightColor = _highlightColor.ToPlatform();
            _background.SetColor(ShimmerDrawable.BaseColor);
        }

        internal void SetRadius(double radius)
        {
            if (_disposed) return;
            _radius = radius;
            float density = Context?.Resources?.DisplayMetrics?.Density ?? 1f;
            _background.SetCornerRadius((float)radius * density);
            InvalidateOutline();
        }

        internal void SetMotion(bool loading, bool forceReducedMotion)
        {
            _loading = loading;
            _forceReducedMotion = forceReducedMotion;
            RefreshMotion();
        }

        private bool IsSystemReducedMotion()
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                return !ValueAnimator.AreAnimatorsEnabled();
            try
            {
                var resolver = Context?.ContentResolver;
                return resolver is not null &&
                       Settings.Global.GetFloat(resolver, Settings.Global.AnimatorDurationScale, 1f) == 0f;
            }
            catch (Java.Lang.SecurityException)
            {
                return false;
            }
        }

        private void RefreshMotion()
        {
            if (_disposed) return;
            bool animate = _connected && SkeletonPolicy.ShouldAnimate(_loading, _forceReducedMotion, IsSystemReducedMotion());
            if (animate)
            {
                ShimmerDrawable.ReduceMotion = false;
                SetState(ShimmerState.Loading, animate: false);
                Resume();
            }
            else
            {
                Pause();
                // Not merely a pulsing animation: only the static base color is drawn.
                SetState(ShimmerState.Content, animate: false);
            }
        }

        protected override void OnAttachedToWindow()
        {
            RefreshMotion();
            base.OnAttachedToWindow();
        }

        public override void OnWindowFocusChanged(bool hasWindowFocus)
        {
            RefreshMotion();
            base.OnWindowFocusChanged(hasWindowFocus);
        }

        protected override void OnConfigurationChanged(Configuration? newConfig)
        {
            base.OnConfigurationChanged(newConfig);
            ApplyAppearance();
            SetRadius(_radius);
            RefreshMotion();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                Background = null;
                _background.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
