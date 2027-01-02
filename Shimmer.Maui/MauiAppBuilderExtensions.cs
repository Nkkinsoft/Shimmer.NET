using Microsoft.Maui.Hosting;

namespace Shimmer.NET.Maui;

/// <summary>Registers the Android Shimmer.NET native handlers.</summary>
public static class MauiAppBuilderExtensions
{
    /// <summary>Register once on the app builder before Build().</summary>
    public static MauiAppBuilder UseShimmer(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureMauiHandlers(static handlers =>
        {
            handlers.AddHandler<SkeletonView, Handlers.AndroidSkeletonHandler>();
            handlers.AddHandler<ShimmerGroupView, Handlers.AndroidShimmerGroupHandler>();
        });
    }
}
