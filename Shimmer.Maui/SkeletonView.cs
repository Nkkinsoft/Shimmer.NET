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

    /// <summary>Identifies the base color override; null uses Material 3 tokens (when enabled) or the selected palette.</summary>
    public static readonly BindableProperty BaseColorProperty = BindableProperty.Create(
        nameof(BaseColor), typeof(Color), typeof(SkeletonView), null);

    /// <summary>Identifies the highlight color override; null uses Material 3 tokens (when enabled) or the selected palette.</summary>
    public static readonly BindableProperty HighlightColorProperty = BindableProperty.Create(
        nameof(HighlightColor), typeof(Color), typeof(SkeletonView), null);

    /// <summary>Identifies the native theme-aware palette property.</summary>
    public static readonly BindableProperty PaletteProperty = BindableProperty.Create(
        nameof(Palette), typeof(ShimmerPalette), typeof(SkeletonView), ShimmerPalette.Neutral,
        validateValue: static (_, value) => value is ShimmerPalette palette && Enum.IsDefined(palette));

    /// <summary>Identifies whether to resolve Material 3 surface container colors from the Android theme before falling back to <see cref="Palette"/>.</summary>
    public static readonly BindableProperty UseMaterial3ColorsProperty = BindableProperty.Create(
        nameof(UseMaterial3Colors), typeof(bool), typeof(SkeletonView), false);

    /// <summary>Identifies the corner radius property, in device-independent pixels.</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(
        nameof(CornerRadius), typeof(double), typeof(SkeletonView), 8d,
        coerceValue: static (_, value) => SkeletonPolicy.Radius((double)value));

    /// <summary>Identifies the duration property, in milliseconds.</summary>
    public static readonly BindableProperty DurationMillisecondsProperty = BindableProperty.Create(
        nameof(DurationMilliseconds), typeof(long), typeof(SkeletonView), 1200L,
        coerceValue: static (_, value) => SkeletonPolicy.Duration((long)value));

    /// <summary>Identifies the repeat delay property, in milliseconds.</summary>
    public static readonly BindableProperty RepeatDelayMillisecondsProperty = BindableProperty.Create(
        nameof(RepeatDelayMilliseconds), typeof(long), typeof(SkeletonView), 0L,
        coerceValue: static (_, value) => SkeletonPolicy.RepeatDelay((long)value));

    /// <summary>Identifies the shimmer tilt angle property, in degrees.</summary>
    public static readonly BindableProperty AngleProperty = BindableProperty.Create(
        nameof(Angle), typeof(double), typeof(SkeletonView), 20d,
        coerceValue: static (_, value) => SkeletonPolicy.Angle((double)value));

    /// <summary>Identifies the highlight band intensity property (0.0 to 1.0).</summary>
    public static readonly BindableProperty IntensityProperty = BindableProperty.Create(
        nameof(Intensity), typeof(double), typeof(SkeletonView), 0.3d,
        coerceValue: static (_, value) => SkeletonPolicy.Unit((double)value, 0.3d));

    /// <summary>Identifies the highlight gradient dropoff property (0.0 to 1.0).</summary>
    public static readonly BindableProperty DropoffProperty = BindableProperty.Create(
        nameof(Dropoff), typeof(double), typeof(SkeletonView), 0.5d,
        coerceValue: static (_, value) => SkeletonPolicy.Unit((double)value, 0.5d));

    /// <summary>Identifies the animation direction property.</summary>
    public static readonly BindableProperty DirectionProperty = BindableProperty.Create(
        nameof(Direction), typeof(ShimmerDirection), typeof(SkeletonView), ShimmerDirection.StartToEnd,
        validateValue: static (_, value) => value is ShimmerDirection direction && Enum.IsDefined(direction));

    /// <summary>Identifies the shimmer gradient shape property (<see cref="ShimmerShape.Linear"/> or <see cref="ShimmerShape.Radial"/>).</summary>
    public static readonly BindableProperty ShapeProperty = BindableProperty.Create(
        nameof(Shape), typeof(ShimmerShape), typeof(SkeletonView), ShimmerShape.Linear,
        validateValue: static (_, value) => value is ShimmerShape shape && Enum.IsDefined(shape));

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

    /// <summary>When true, attempts to resolve Material 3 surface container colors from the host theme before falling back to <see cref="Palette"/>.</summary>
    public bool UseMaterial3Colors { get => (bool)GetValue(UseMaterial3ColorsProperty); set => SetValue(UseMaterial3ColorsProperty, value); }

    /// <summary>Corner radius in device-independent pixels; use a large radius for a circle/pill.</summary>
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    /// <summary>Duration of one cycle, clamped to 100–60,000 ms.</summary>
    public long DurationMilliseconds { get => (long)GetValue(DurationMillisecondsProperty); set => SetValue(DurationMillisecondsProperty, value); }

    /// <summary>Pause between repeat cycles, clamped to 0–60,000 ms.</summary>
    public long RepeatDelayMilliseconds { get => (long)GetValue(RepeatDelayMillisecondsProperty); set => SetValue(RepeatDelayMillisecondsProperty, value); }

    /// <summary>Tilt angle of the linear shimmer sweep in degrees.</summary>
    public double Angle { get => (double)GetValue(AngleProperty); set => SetValue(AngleProperty, value); }

    /// <summary>Relative width of the highlight band (0.0 to 1.0).</summary>
    public double Intensity { get => (double)GetValue(IntensityProperty); set => SetValue(IntensityProperty, value); }

    /// <summary>Gradient sharpness/dropoff of the highlight edges (0.0 to 1.0).</summary>
    public double Dropoff { get => (double)GetValue(DropoffProperty); set => SetValue(DropoffProperty, value); }

    /// <summary>Direction; defaults to reading order and respects inherited RTL flow.</summary>
    public ShimmerDirection Direction { get => (ShimmerDirection)GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }

    /// <summary>Gradient shape: <see cref="ShimmerShape.Linear"/> or <see cref="ShimmerShape.Radial"/>.</summary>
    public ShimmerShape Shape { get => (ShimmerShape)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

    /// <summary>Native Sweep, Pulse or Wave animation style.</summary>
    public ShimmerStyle AnimationStyle { get => (ShimmerStyle)GetValue(AnimationStyleProperty); set => SetValue(AnimationStyleProperty, value); }

    /// <summary>Force a static placeholder; system-disabled animations are always honored.</summary>
    public bool ReduceMotion { get => (bool)GetValue(ReduceMotionProperty); set => SetValue(ReduceMotionProperty, value); }

    /// <summary>Snapshot of native animator state (including synchronized <see cref="ShimmerGroupView"/> clocks). Query on the UI thread for diagnostics.</summary>
    public bool IsAnimating => Handler is Handlers.AndroidSkeletonHandler handler && handler.IsPlatformAnimating;
}
