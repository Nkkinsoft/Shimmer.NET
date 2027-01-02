using Shimmer.NET.Maui;

namespace Shimmer.Maui.Sample;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiApp<App>()
        .UseShimmer()
        .Build();
}
