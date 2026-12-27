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

    /// <summary>Creates a content host with stable child wrappers.</summary>
    public ShimmerContentView()
    {
        AutomationProperties.SetExcludedWithChildren(_skeletonHost, true);
        var layout = new Grid();
        layout.Children.Add(_contentHost);
        layout.Children.Add(_skeletonHost);
        // Set the inherited Content only internally; consumers assign LoadedContent/Skeleton.
        base.Content = layout;
        RefreshVisibility();
    }

    /// <summary>True to display Skeleton and hide LoadedContent.</summary>
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }

    /// <summary>Skeleton template/layout. Treat as decorative and non-interactive.</summary>
    public View? Skeleton { get => (View?)GetValue(SkeletonProperty); set => SetValue(SkeletonProperty, value); }

    /// <summary>Normal interactive content. Its own IsVisible/bindings are not changed.</summary>
    public View? LoadedContent { get => (View?)GetValue(LoadedContentProperty); set => SetValue(LoadedContentProperty, value); }

    private void RefreshVisibility()
    {
        _skeletonHost.IsVisible = IsLoading;
        _contentHost.IsVisible = !IsLoading;
    }
}
