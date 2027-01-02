using Android.Content;
using Android.Runtime;
using Android.Views;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Shimmer.NET.Widgets;

namespace Shimmer.NET.Maui.Handlers;

/// <summary>
/// Maps <see cref="ShimmerGroupView"/> to a native Android <see cref="ShimmerGroup"/> so all
/// nested <see cref="SkeletonView"/> controls share a single native clock.
/// </summary>
public sealed class AndroidShimmerGroupHandler : ViewHandler<ShimmerGroupView, ShimmerGroup>
{
    /// <summary>Property map for <see cref="ShimmerGroupView"/>.</summary>
    public static readonly IPropertyMapper<ShimmerGroupView, AndroidShimmerGroupHandler> Mapper =
        new PropertyMapper<ShimmerGroupView, AndroidShimmerGroupHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IContentView.Content)] = MapContent,
            [nameof(ShimmerGroupView.DurationMilliseconds)] = MapDuration,
            [nameof(ShimmerGroupView.RepeatDelayMilliseconds)] = MapRepeatDelay,
            [nameof(ShimmerGroupView.StaggerDelayMilliseconds)] = MapStaggerDelay,
            [nameof(ShimmerGroupView.UseSharedShader)] = MapUseSharedShader,
        };

    /// <summary>Creates a handler using the default property map.</summary>
    public AndroidShimmerGroupHandler() : base(Mapper) { }

    /// <inheritdoc/>
    protected override ShimmerGroup CreatePlatformView()
    {
        var group = new NativeShimmerGroup(Context)
        {
            CrossPlatformMeasure = VirtualViewMeasure,
            CrossPlatformArrange = VirtualViewArrange,
        };
        return group;
    }

    /// <inheritdoc/>
    protected override void DisconnectHandler(ShimmerGroup platformView)
    {
        if (platformView is NativeShimmerGroup nativeGroup)
        {
            nativeGroup.CrossPlatformMeasure = null;
            nativeGroup.CrossPlatformArrange = null;
        }
        platformView.Stop();
        platformView.RemoveAllViews();
        base.DisconnectHandler(platformView);
    }

    private Size VirtualViewMeasure(double widthConstraint, double heightConstraint)
        => VirtualView is IContentView contentView
            ? contentView.CrossPlatformMeasure(widthConstraint, heightConstraint)
            : Size.Zero;

    private Size VirtualViewArrange(Rect bounds)
        => VirtualView is IContentView contentView
            ? contentView.CrossPlatformArrange(bounds)
            : Size.Zero;

    private static void MapContent(AndroidShimmerGroupHandler handler, ShimmerGroupView view)
    {
        var platformView = handler.PlatformView;
        platformView.RemoveAllViews();

        if (handler.MauiContext is null) return;
        if (view is IContentView contentView && contentView.PresentedContent is IView presented)
        {
            var nativeChild = presented.ToPlatform(handler.MauiContext);
            platformView.AddView(nativeChild, new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent));
        }
    }

    private static void MapDuration(AndroidShimmerGroupHandler handler, ShimmerGroupView view)
        => handler.PlatformView.Duration = view.DurationMilliseconds;

    private static void MapRepeatDelay(AndroidShimmerGroupHandler handler, ShimmerGroupView view)
        => handler.PlatformView.RepeatDelay = view.RepeatDelayMilliseconds;

    private static void MapStaggerDelay(AndroidShimmerGroupHandler handler, ShimmerGroupView view)
        => handler.PlatformView.StaggerDelay = view.StaggerDelayMilliseconds;

    private static void MapUseSharedShader(AndroidShimmerGroupHandler handler, ShimmerGroupView view)
        => handler.PlatformView.UseSharedShader = view.UseSharedShader;

    private sealed class NativeShimmerGroup : ShimmerGroup
    {
        internal Func<double, double, Size>? CrossPlatformMeasure { get; set; }
        internal Func<Rect, Size>? CrossPlatformArrange { get; set; }

        internal NativeShimmerGroup(Context context) : base(context) { }

        private NativeShimmerGroup(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

        protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
        {
            var measure = CrossPlatformMeasure;
            var context = Context;
            if (measure is null || context is null)
            {
                base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
                return;
            }

            var widthMode = MeasureSpec.GetMode(widthMeasureSpec);
            var heightMode = MeasureSpec.GetMode(heightMeasureSpec);
            double widthConstraint = widthMode == MeasureSpecMode.Unspecified
                ? double.PositiveInfinity
                : context.FromPixels(MeasureSpec.GetSize(widthMeasureSpec));
            double heightConstraint = heightMode == MeasureSpecMode.Unspecified
                ? double.PositiveInfinity
                : context.FromPixels(MeasureSpec.GetSize(heightMeasureSpec));

            var desired = measure(widthConstraint, heightConstraint);
            int widthPx = widthMode == MeasureSpecMode.Exactly
                ? MeasureSpec.GetSize(widthMeasureSpec)
                : (int)Math.Ceiling(context.ToPixels(desired.Width));
            int heightPx = heightMode == MeasureSpecMode.Exactly
                ? MeasureSpec.GetSize(heightMeasureSpec)
                : (int)Math.Ceiling(context.ToPixels(desired.Height));

            widthPx = Math.Max(0, widthPx);
            heightPx = Math.Max(0, heightPx);

            if (ChildCount > 0)
            {
                var child = GetChildAt(0);
                child?.Measure(
                    MeasureSpec.MakeMeasureSpec(widthPx, MeasureSpecMode.Exactly),
                    MeasureSpec.MakeMeasureSpec(heightPx, MeasureSpecMode.Exactly));
            }

            SetMeasuredDimension(widthPx, heightPx);
        }

        protected override void OnLayout(bool changed, int l, int t, int r, int b)
        {
            // Runs ShimmerGroup's child discovery and shared-shader refresh across nested MAUI views.
            base.OnLayout(changed, l, t, r, b);

            var arrange = CrossPlatformArrange;
            var context = Context;
            if (arrange is null || context is null) return;

            double width = context.FromPixels(Math.Max(0, r - l));
            double height = context.FromPixels(Math.Max(0, b - t));
            arrange(new Rect(0, 0, width, height));
        }
    }
}
