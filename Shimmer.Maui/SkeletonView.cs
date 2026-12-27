using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Shimmer.NET.Drawables;

namespace Shimmer.NET.Maui;

/// <summary>
/// A lightweight, decorative native Android skeleton block. Specify a width/height or lay it out
/// in a sized row. Uses native shimmer rendering rather than a managed MAUI animation loop.
/// </summary>
public sealed class SkeletonView : View
{
    /// <summary>Identifies the loading animation property.</summary>
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(
        nameof(IsLoading), typeof(bool), typeof(SkeletonView), true);

    /// <summary>Identifies the base color override; null uses the selected palette.</summary>
    public static readonly BindableProperty BaseColorProperty = BindableProperty.Create(
        nameof(BaseColor), typeof(Color), typeof(SkeletonView), null);

    /// <summary>Identifies the highlight color override; null uses the selected palette.</summary>
    public static readonly BindableProperty HighlightColorProperty = BindableProperty.Create(
        nameof(HighlightColor), typeof(Color), typeof(SkeletonView), null);

    /// <summary>Identifies the native theme-aware palette property.</summary>
    public static readonly BindableProperty PaletteProperty = BindableProperty.Create(
        nameof(Palette), typeof(ShimmerPalette), typeof(SkeletonView), ShimmerPalette.Neutral,
        validateValue: static (_, value) => value is ShimmerPalette palette && Enum.IsDefined(palette));

    /// <summary>Identifies the corner radius property, in device-independent pixels.</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(
        nameof(CornerRadius), typeof(double), typeof(SkeletonView), 8d,
        coerceValue: static (_, value) => SkeletonPolicy.Radius((double)value));

    /// <summary>Identifies the duration property, in milliseconds.</summary>
    public static readonly BindableProperty DurationMillisecondsProperty = BindableProperty.Create(
        nameof(DurationMilliseconds), typeof(long), typeof(SkeletonView), 1200L,
        coerceValue: static (_, value) => SkeletonPolicy.Duration((long)value));

    /// <summary>Identifies the animation direction property.</summary>
    public static readonly BindableProperty DirectionProperty = BindableProperty.Create(
        nameof(Direction), typeof(ShimmerDirection), typeof(SkeletonView), ShimmerDirection.StartToEnd,
        validateValue: static (_, value) => value is ShimmerDirection direction && Enum.IsDefined(direction));

    /// <summary>Identifies the animation style property.</summary>
    public static readonly BindableProperty AnimationStyleProperty = BindableProperty.Create(
        nameof(AnimationStyle), typeof(ShimmerStyle), typeof(SkeletonView), ShimmerStyle.Sweep,
        validateValue: static (_, value) => value is ShimmerStyle style && Enum.IsDefined(style));

    /// <summary>Identifies a caller override that forces a static placeholder.</summary>
    public static readonly BindableProperty ReduceMotionProperty = BindableProperty.Create(
        nameof(ReduceMotion), typeof(bool), typeof(SkeletonView), false);

    /// <summary>Creates a decorative, touch-transparent block excluded from the accessibility tree.</summary>
    public SkeletonView()
    {
        InputTransparent = true;
        AutomationProperties.SetExcludedWithChildren(this, true);
    }

    /// <summary>Whether to animate. False leaves only the static base color.</summary>
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }

    /// <summary>Optional base color; use this instead of Background.</summary>
    public Color? BaseColor { get => (Color?)GetValue(BaseColorProperty); set => SetValue(BaseColorProperty, value); }

    /// <summary>Optional gradient highlight color.</summary>
    public Color? HighlightColor { get => (Color?)GetValue(HighlightColorProperty); set => SetValue(HighlightColorProperty, value); }

    /// <summary>Native palette, adapting to the Android light/dark configuration.</summary>
    public ShimmerPalette Palette { get => (ShimmerPalette)GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }

    /// <summary>Corner radius in device-independent pixels; use a large radius for a circle/pill.</summary>
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    /// <summary>Duration of one cycle, clamped to 100–60,000 ms.</summary>
    public long DurationMilliseconds { get => (long)GetValue(DurationMillisecondsProperty); set => SetValue(DurationMillisecondsProperty, value); }

    /// <summary>Direction; defaults to reading order and respects inherited RTL flow.</summary>
    public ShimmerDirection Direction { get => (ShimmerDirection)GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }

    /// <summary>Native Sweep, Pulse or Wave animation style.</summary>
    public ShimmerStyle AnimationStyle { get => (ShimmerStyle)GetValue(AnimationStyleProperty); set => SetValue(AnimationStyleProperty, value); }

    /// <summary>Force a static placeholder; system-disabled animations are always honored.</summary>
    public bool ReduceMotion { get => (bool)GetValue(ReduceMotionProperty); set => SetValue(ReduceMotionProperty, value); }

    /// <summary>Snapshot of native animator state. Query on the UI thread for diagnostics.</summary>
    public bool IsAnimating => Handler is Handlers.AndroidSkeletonHandler handler
                               && handler.PlatformView?.ShimmerDrawable.IsStarted == true;
}
