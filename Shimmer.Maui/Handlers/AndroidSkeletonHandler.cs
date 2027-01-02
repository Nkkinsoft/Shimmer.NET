using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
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
            [nameof(SkeletonView.UseMaterial3Colors)] = MapAppearance,
            [nameof(SkeletonView.CornerRadius)] = MapRadius,
            [nameof(SkeletonView.DurationMilliseconds)] = MapDuration,
            [nameof(SkeletonView.RepeatDelayMilliseconds)] = MapRepeatDelay,
            [nameof(SkeletonView.Angle)] = MapAngle,
            [nameof(SkeletonView.Intensity)] = MapIntensity,
            [nameof(SkeletonView.Dropoff)] = MapDropoff,
            [nameof(SkeletonView.Direction)] = MapDirection,
            [nameof(SkeletonView.Shape)] = MapShape,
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

    internal bool IsPlatformAnimating
    {
        get
        {
            var view = PlatformView;
            if (view is null) return false;
            var drawable = view.ShimmerDrawable;
            if (drawable.IsStarted) return true;
            if (!drawable.IsExternallyDriven || !drawable.IsLoading || !drawable.HostVisible) return false;

            for (var parent = view.Parent; parent is Android.Views.View p; parent = p.Parent)
            {
                if (p is ShimmerGroup group) return group.IsClockRunning;
            }
            return false;
        }
    }

    private static void MapAppearance(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetAppearance(
            view.Palette, view.UseMaterial3Colors, view.BaseColor, view.HighlightColor);

    private static void MapRadius(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetRadius(view.CornerRadius);

    private static void MapDuration(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Duration = view.DurationMilliseconds;

    private static void MapRepeatDelay(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetRepeatDelay(view.RepeatDelayMilliseconds);

    private static void MapAngle(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Angle = (float)view.Angle;

    private static void MapIntensity(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Intensity = (float)view.Intensity;

    private static void MapDropoff(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Dropoff = (float)view.Dropoff;

    private static void MapDirection(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Direction = view.Direction;

    private static void MapShape(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Shape = view.Shape;

    private static void MapStyle(AndroidSkeletonHandler handler, SkeletonView view)
        => handler.PlatformView.ShimmerDrawable.Style = view.AnimationStyle;

    private static void MapMotion(AndroidSkeletonHandler handler, SkeletonView view)
        => ((NativeSkeleton)handler.PlatformView).SetMotion(view.IsLoading, view.ReduceMotion);

    // A single clipped rounded rectangle needs no child traversal, bitmap, or SaveLayer mask.
    // Native lifecycle in ShimmerFrameLayout handles visibility, attach/detach and window focus.
    private sealed class NativeSkeleton : ShimmerFrameLayout
    {
        private readonly GradientDrawable _background = new();
        private readonly RoundedOutlineProvider _outlineProvider = new();
        private ShimmerPalette _palette = ShimmerPalette.Neutral;
        private bool _useMaterial3Colors;
        private MauiColor? _baseColor;
        private MauiColor? _highlightColor;
        private double _radius = 8;
        private bool _connected, _loading, _forceReducedMotion, _isAnimatingState, _disposed;

        internal NativeSkeleton(Context context) : base(context) => Initialize();

        // Android may reactivate a managed peer for a Java instance after collection.
        private NativeSkeleton(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
            => Initialize();

        private void Initialize()
        {
            Background = _background;
            OutlineProvider = _outlineProvider;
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

        internal void SetAppearance(ShimmerPalette palette, bool useMaterial3Colors, MauiColor? baseColor, MauiColor? highlightColor)
        {
            if (_palette == palette
                && _useMaterial3Colors == useMaterial3Colors
                && Equals(_baseColor, baseColor)
                && Equals(_highlightColor, highlightColor))
            {
                return;
            }
            _palette = palette;
            _useMaterial3Colors = useMaterial3Colors;
            _baseColor = baseColor;
            _highlightColor = highlightColor;
            ApplyAppearance();
        }

        internal void SetRepeatDelay(long repeatDelayMs)
        {
            if (_disposed) return;
            ShimmerDrawable.RepeatDelay = repeatDelayMs;
            UpdateBackgroundFill();
        }

        private void ApplyAppearance()
        {
            if (_disposed) return;

            bool needsDefaultColor = _baseColor is null || _highlightColor is null;
            if (needsDefaultColor)
            {
                bool appliedM3 = _useMaterial3Colors && ApplyMaterial3Colors();
                if (!appliedM3)
                {
                    var uiMode = Context?.Resources?.Configuration?.UiMode ?? 0;
                    ShimmerDrawable.ApplyPalette(_palette, (uiMode & UiMode.NightMask) == UiMode.NightYes);
                }
            }

            if (_baseColor is not null) ShimmerDrawable.BaseColor = _baseColor.ToPlatform();
            if (_highlightColor is not null) ShimmerDrawable.HighlightColor = _highlightColor.ToPlatform();
            UpdateBackgroundFill();
        }

        private void UpdateBackgroundFill()
        {
            if (_disposed) return;
            // Avoid double-blending translucent BaseColor under the active overlay sweep while
            // still showing BaseColor when static or during a repeat-delay pause.
            var baseColor = ShimmerDrawable.BaseColor;
            bool skipFill = _isAnimatingState && baseColor.A < 255 && ShimmerDrawable.RepeatDelay == 0;
            _background.SetColor(skipFill ? Android.Graphics.Color.Transparent : baseColor);
        }

        internal void SetRadius(double radius)
        {
            if (_disposed) return;
            _radius = radius;
            float density = Context?.Resources?.DisplayMetrics?.Density ?? 1f;
            float radiusPx = (float)radius * density;
            _background.SetCornerRadius(radiusPx);
            _outlineProvider.RadiusPx = radiusPx;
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
            _isAnimatingState = animate;
            UpdateBackgroundFill();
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
                OutlineProvider = null;
                _background.Dispose();
                _outlineProvider.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class RoundedOutlineProvider : ViewOutlineProvider
        {
            public float RadiusPx { get; set; }

            public RoundedOutlineProvider() { }

            private RoundedOutlineProvider(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

            public override void GetOutline(Android.Views.View? view, Outline? outline)
            {
                if (view is null || outline is null) return;
                outline.SetRoundRect(0, 0, view.Width, view.Height, RadiusPx);
            }
        }
    }
}
