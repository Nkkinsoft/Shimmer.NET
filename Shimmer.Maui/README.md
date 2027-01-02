# Shimmer.NET.Maui

Native Android skeleton loading for .NET MAUI 10 and 11. Uses the pure-C# [Shimmer.NET](https://www.nuget.org/packages/Shimmer.NET) Android drawable and `ShimmerGroup` clock directly — no SkiaSharp, Java/Kotlin bindings, MAUI timers, or managed per-frame animation callbacks.

**Platform scope:** Android API 24+, `net10.0-android36.0` and `net11.0-android37.0` (depends on `Shimmer.NET >= 2.1.1`). iOS, Mac Catalyst and Windows are not in this package.

## Register

```csharp
using Shimmer.NET.Maui;

// in MauiProgram.CreateMauiApp():
builder.UseMauiApp<App>().UseShimmer();
```

`UseShimmer()` registers both `SkeletonView` (`AndroidSkeletonHandler`) and `ShimmerGroupView` (`AndroidShimmerGroupHandler`).

## XAML

```xml
xmlns:shimmer="clr-namespace:Shimmer.NET.Maui;assembly=Shimmer.NET.Maui"
```

```xml
<shimmer:ShimmerContentView IsLoading="{Binding IsBusy}"
                            TransitionDurationMilliseconds="180"
                            HeightRequest="110">
    <shimmer:ShimmerContentView.Skeleton>
        <shimmer:ShimmerGroupView DurationMilliseconds="1200" StaggerDelayMilliseconds="70">
            <Grid ColumnDefinitions="48,*" ColumnSpacing="12">
                <shimmer:SkeletonView HeightRequest="48" CornerRadius="24"
                                      VerticalOptions="Start" Palette="Cool" />
                <VerticalStackLayout Grid.Column="1" Spacing="10">
                    <shimmer:SkeletonView HeightRequest="16" Palette="Cool" />
                    <shimmer:SkeletonView HeightRequest="12" WidthRequest="96"
                                          HorizontalOptions="Start" Palette="Cool" />
                    <shimmer:SkeletonView HeightRequest="12" AnimationStyle="Wave" Palette="Cool" />
                </VerticalStackLayout>
            </Grid>
        </shimmer:ShimmerGroupView>
    </shimmer:ShimmerContentView.Skeleton>
    <shimmer:ShimmerContentView.LoadedContent>
        <VerticalStackLayout>
            <Label Text="{Binding ProductName}" />
            <Label Text="{Binding ProductDescription}" />
        </VerticalStackLayout>
    </shimmer:ShimmerContentView.LoadedContent>
</shimmer:ShimmerContentView>
```

Explicit skeleton templates keep the view hierarchy intentional: they don't turn actual user text or images into masks. `ShimmerContentView` retains both views in distinct wrappers and collapses (or optionally cross-fades) the hidden wrapper without mutating your view's own `IsVisible` or bindings. Wrap your skeleton layout in `ShimmerGroupView` whenever you want all nested `SkeletonView` blocks to sweep in lockstep (or with a cascading `StaggerDelayMilliseconds`) off a single native clock.

## `SkeletonView` Properties

| Property | Default | Purpose |
|---|---|---|
| `IsLoading` | `true` | Animate; `false` renders a static base-color placeholder |
| `Palette` | `Neutral` | Theme-aware Android palette (`Neutral`, `Warm`, `Cool`, `HighContrast`) |
| `UseMaterial3Colors` | `false` | Resolves Material 3 `colorSurfaceContainer` / `colorSurfaceContainerHighest` before falling back to `Palette` |
| `BaseColor` / `HighlightColor` | `null` | Optional MAUI colors; support `AppThemeBinding` and normal bindings |
| `CornerRadius` | `8` | Density-independent px; clamped `0–4096` (clipped natively via `ViewOutlineProvider`) |
| `DurationMilliseconds` | `1200` | Cycle duration; `100–60,000` ms |
| `RepeatDelayMilliseconds` | `0` | Pause between cycles; `0–60,000` ms |
| `Angle` | `20` | Tilt angle of linear sweeps in degrees |
| `Intensity` / `Dropoff` | `0.3` / `0.5` | Highlight band width and edge sharpness (`0.0–1.0`) |
| `Direction` | `StartToEnd` | Inherited RTL-aware reading direction, or fixed direction |
| `Shape` | `Linear` | `Linear` or `Radial` gradient |
| `AnimationStyle` | `Sweep` | `Sweep`, `Pulse`, or `Wave` |
| `ReduceMotion` | `false` | Force static placeholder; Android disabled animations always take precedence |
| `IsAnimating` | read-only | UI-thread native clock diagnostic (standalone or group-driven) |

## `ShimmerGroupView` Properties

| Property | Default | Purpose |
|---|---|---|
| `DurationMilliseconds` | `1200` | Shared sweep duration across all descendant `SkeletonView`s (`100–60,000` ms) |
| `RepeatDelayMilliseconds` | `0` | Shared pause between sweeps (`0–60,000` ms) |
| `StaggerDelayMilliseconds` | `0` | Per-child phase offset for cascading ripples (`0–60,000` ms) |
| `UseSharedShader` | `false` | Shares one native gradient shader and once-per-frame matrix across matching blocks when `StaggerDelayMilliseconds == 0` |
| `IsClockRunning` | read-only | UI-thread diagnostic reporting whether the shared native clock is ticking |

## Build and test from source

```bash
dotnet workload install maui-android
dotnet pack Shimmer/Shimmer.csproj -c Release -o artifacts/maui-feed
dotnet pack Shimmer.Maui/Shimmer.Maui.csproj -c Release -o artifacts/maui-feed -p:RestoreAdditionalProjectSources="$PWD/artifacts/maui-feed"
python Shimmer.Maui/verify-package.py artifacts/maui-feed
dotnet run --project Shimmer.Maui.Tests -f net10.0 -c Release
dotnet run --project Shimmer.Maui.Tests -f net11.0 -c Release
dotnet build Shimmer.Maui.Sample/Shimmer.Maui.Sample.csproj -f net11.0-android37.0 -c Release -p:RestoreAdditionalProjectSources="$PWD/artifacts/maui-feed"
```
