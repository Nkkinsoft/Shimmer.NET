using Microsoft.Maui.Hosting;

namespace Shimmer.NET.Maui;

/// <summary>Registers the Android Shimmer.NET native handler.</summary>
public static class MauiAppBuilderExtensions
{
    /// <summary>Register once on the app builder before Build().</summary>
    public static MauiAppBuilder UseShimmer(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureMauiHandlers(handlers =>
            handlers.AddHandler<SkeletonView, Handlers.AndroidSkeletonHandler>());
    }
}
