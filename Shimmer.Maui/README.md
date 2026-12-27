# Shimmer.NET.Maui

Native Android skeleton loading for .NET MAUI 10 and 11. Uses the existing pure-C# Shimmer.NET Android drawable, not SKIA, Java/Kotlin bindings, a MAUI timer, or a managed per-frame animation callback.

**Preview:** Android API 24+, `net10.0-android36.0` and `net11.0-android37.0`. iOS, Mac Catalyst and Windows are not in this package. Both the wrapper and the pinned matching Shimmer.NET core preview must be available in your feed together. Not yet published as part of this candidate.

## Register

```csharp
using Shimmer.NET.Maui;

// in MauiProgram.CreateMauiApp():
builder.UseMauiApp<App>().UseShimmer();
```

## XAML

```xml
xmlns:shimmer="clr-namespace:Shimmer.NET.Maui;assembly=Shimmer.NET.Maui"
```

```xml
<shimmer:ShimmerContentView IsLoading="{Binding IsBusy}" HeightRequest="110">
    <shimmer:ShimmerContentView.Skeleton>
        <Grid ColumnDefinitions="48,*" ColumnSpacing="12">
            <shimmer:SkeletonView HeightRequest="48" CornerRadius="24"
                                  VerticalOptions="Start" Palette="Cool" />
            <VerticalStackLayout Grid.Column="1" Spacing="10">
                <shimmer:SkeletonView HeightRequest="16" />
                <shimmer:SkeletonView HeightRequest="12" WidthRequest="96"
                                      HorizontalOptions="Start" />
                <shimmer:SkeletonView HeightRequest="12" AnimationStyle="Wave" />
            </VerticalStackLayout>
        </Grid>
    </shimmer:ShimmerContentView.Skeleton>
    <shimmer:ShimmerContentView.LoadedContent>
        <VerticalStackLayout>
            <Label Text="{Binding ProductName}" />
            <Label Text="{Binding ProductDescription}" />
        </VerticalStackLayout>
    </shimmer:ShimmerContentView.LoadedContent>
</shimmer:ShimmerContentView>
```

Explicit skeleton templates keep the view hierarchy intentional: they don't turn actual user text or images into masks. The loaded/skeleton MAUI views are retained in distinct wrappers; the hidden wrapper is collapsed rather than mutating the supplied view's own visibility or bindings. Assign two distinct views, use the `LoadedContent` and `Skeleton` properties (not the inherited ContentView.Content), and size the host consistently to prevent layout shifts. Skeletons are decorative and should contain no actionable controls. Use your own accessible loading announcement outside the skeleton where appropriate.

## C#

```csharp
var skeleton = new SkeletonView
{
    HeightRequest = 20,
    CornerRadius = 8,
    DurationMilliseconds = 1200,
    Direction = Shimmer.NET.Drawables.ShimmerDirection.StartToEnd,
    Palette = Shimmer.NET.Drawables.ShimmerPalette.Warm
};
skeleton.SetBinding(SkeletonView.IsLoadingProperty, nameof(MyViewModel.IsBusy));
```

| Property | Default | Purpose |
|---|---|---|
| IsLoading | true | Animate; false keeps a solid base block |
| Palette | Neutral | Theme-aware Android palette (Warm/Cool/HighContrast also available) |
| BaseColor / HighlightColor | null | Optional MAUI colors; support AppThemeBinding/normal bindings |
| CornerRadius | 8 | Density-independent px; clamped 0–4096 |
| DurationMilliseconds | 1200 | Cycle duration; 100–60,000 ms |
| Direction | StartToEnd | Inherited RTL-aware reading direction, or fixed direction |
| AnimationStyle | Sweep | Sweep, Pulse, Wave |
| ReduceMotion | false | Force static placeholder; Android disabled animations always take precedence |
| IsAnimating | read-only | UI-thread native clock diagnostic, not a bindable state |

Use BaseColor rather than MAUI Background (the native rounded background is reserved by the handler). Native visibility, detach, and window focus stop the clock without a global application event subscription. System animation settings are refreshed on attachment, focus changes and Android configuration changes, rather than polled every frame. The dedicated simple block uses native outline clipping and no content mask pass. Default palettes track Android configuration; use AppThemeBinding for apps with their own light/dark overrides.

- On .NET 10, the core RecyclerView already raises AndroidX Collection and Lifecycle versions; the wrapper aligns the existing transitive Lifecycle, Collection and SavedState KTX families so builds remain constraint-clean.

No automatic skeleton tree generation, synchronized MAUI groups, accessibility announcement, iOS backend, or absolute zero-allocation claim is included in this preview.

## Build and test from source (no publication)

The MAUI package has an intentionally exact dependency `[2.1.1-preview.1]` on the locally built core. The packages have not been published. Coordinate the final core and wrapper versions in a separate tested release.

```bash
dotnet workload install maui-android
dotnet pack Shimmer/Shimmer.csproj -c Release -o artifacts/maui-feed -p:Version=2.1.1-preview.1 -p:PackageValidationBaselineVersion=2.1.0
dotnet pack Shimmer.Maui/Shimmer.Maui.csproj -c Release -o artifacts/maui-feed -p:RestoreAdditionalProjectSources="$PWD/artifacts/maui-feed"
dotnet run --project Shimmer.Maui.Tests -f net10.0 -c Release
dotnet run --project Shimmer.Maui.Tests -f net11.0 -c Release
dotnet build Shimmer.Maui.Sample/Shimmer.Maui.Sample.csproj -f net11.0-android37.0 -c Debug -p:RestoreAdditionalProjectSources="$PWD/artifacts/maui-feed"
```

The sample consumes the actual two NuGet packages rather than ProjectReference. Install its separate `com.nkkinsoft.shimmer.mauipreview` app, tap **Run device self-test**, toggle loading/reduced motion/RTL, then background and return. Also test Android's animation scale at 0 and on, rotate, check light/dark palettes and rounded corners, and navigate with loading active. Verify the real loaded button remains interactive and hidden skeletons do not consume interaction or accessibility focus. Device execution and visual parity are release gates, not established by building the APK.
