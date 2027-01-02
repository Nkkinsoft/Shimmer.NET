using Microsoft.Maui.Controls;

namespace Shimmer.NET.Maui;

/// <summary>
/// Switches between explicit skeleton and loaded MAUI content. Hidden content is retained, not
/// rebuilt or modified. Supply both views and reserve consistent bounds to avoid layout shift.
/// </summary>
[ContentProperty(nameof(LoadedContent))]
public sealed class ShimmerContentView : ContentView
{
    private readonly ContentView _skeletonHost = new() { InputTransparent = true, IsVisible = false };
    private readonly ContentView _contentHost = new();
    private int _transitionVersion;

    /// <summary>Identifies whether the skeleton is shown.</summary>
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(
        nameof(IsLoading), typeof(bool), typeof(ShimmerContentView), false,
        propertyChanged: static (bindable, _, _) => ((ShimmerContentView)bindable).RefreshVisibility());

    /// <summary>Identifies the user-provided skeleton view.</summary>
    public static readonly BindableProperty SkeletonProperty = BindableProperty.Create(
        nameof(Skeleton), typeof(View), typeof(ShimmerContentView), null,
        propertyChanged: static (bindable, _, value) =>
            ((ShimmerContentView)bindable)._skeletonHost.Content = (View?)value);

    /// <summary>Identifies the user-provided loaded view.</summary>
    public static readonly BindableProperty LoadedContentProperty = BindableProperty.Create(
        nameof(LoadedContent), typeof(View), typeof(ShimmerContentView), null,
        propertyChanged: static (bindable, _, value) =>
            ((ShimmerContentView)bindable)._contentHost.Content = (View?)value);

    /// <summary>Identifies an optional cross-fade duration in milliseconds (0 switches immediately).</summary>
    public static readonly BindableProperty TransitionDurationMillisecondsProperty = BindableProperty.Create(
        nameof(TransitionDurationMilliseconds), typeof(long), typeof(ShimmerContentView), 0L,
        coerceValue: static (_, value) => SkeletonPolicy.TransitionDuration((long)value));

    /// <summary>Creates a content host with stable child wrappers.</summary>
    public ShimmerContentView()
    {
        AutomationProperties.SetExcludedWithChildren(_skeletonHost, true);
        var layout = new Grid();
        layout.Children.Add(_contentHost);
        layout.Children.Add(_skeletonHost);
        // Set the inherited Content only internally; consumers assign LoadedContent/Skeleton.
        base.Content = layout;
        ApplyImmediateVisibility(IsLoading);
    }

    /// <summary>True to display Skeleton and hide LoadedContent.</summary>
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }

    /// <summary>Skeleton template/layout. Treat as decorative and non-interactive.</summary>
    public View? Skeleton { get => (View?)GetValue(SkeletonProperty); set => SetValue(SkeletonProperty, value); }

    /// <summary>Normal interactive content. Its own IsVisible/bindings are not changed.</summary>
    public View? LoadedContent { get => (View?)GetValue(LoadedContentProperty); set => SetValue(LoadedContentProperty, value); }

    /// <summary>Optional cross-fade duration in milliseconds (0–2,000 ms). Defaults to 0 (instant switch).</summary>
    public long TransitionDurationMilliseconds
    {
        get => (long)GetValue(TransitionDurationMillisecondsProperty);
        set => SetValue(TransitionDurationMillisecondsProperty, value);
    }

    private void RefreshVisibility()
    {
        int version = ++_transitionVersion;
        bool loading = IsLoading;
        long duration = TransitionDurationMilliseconds;

        _skeletonHost.AbortAnimation("FadeTo");
        _contentHost.AbortAnimation("FadeTo");

        if (duration <= 0 || Handler is null)
        {
            ApplyImmediateVisibility(loading);
            return;
        }

        _ = RunTransitionAsync(version, loading, (uint)duration);
    }

    private void ApplyImmediateVisibility(bool loading)
    {
        _skeletonHost.Opacity = loading ? 1d : 0d;
        _contentHost.Opacity = loading ? 0d : 1d;
        _skeletonHost.IsVisible = loading;
        _contentHost.IsVisible = !loading;
    }

    private async Task RunTransitionAsync(int version, bool loading, uint durationMs)
    {
        var incoming = loading ? _skeletonHost : _contentHost;
        var outgoing = loading ? _contentHost : _skeletonHost;

        incoming.Opacity = 0d;
        incoming.IsVisible = true;
        outgoing.IsVisible = true;

        await Task.WhenAll(
            incoming.FadeToAsync(1d, durationMs, Easing.CubicOut),
            outgoing.FadeToAsync(0d, durationMs, Easing.CubicIn));

        if (version != _transitionVersion) return;

        outgoing.IsVisible = false;
        incoming.Opacity = 1d;
        outgoing.Opacity = 0d;
    }
}
