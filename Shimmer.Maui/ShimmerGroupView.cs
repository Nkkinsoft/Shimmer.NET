using Microsoft.Maui.Controls;

namespace Shimmer.NET.Maui;

/// <summary>
/// A native-backed container that synchronizes every descendant <see cref="SkeletonView"/> inside
/// any MAUI layout (<see cref="Grid"/>, <see cref="VerticalStackLayout"/>, etc.) onto a single
/// native Android <see cref="Shimmer.NET.Widgets.ShimmerGroup"/> clock, with optional stagger and
/// shared-shader reuse.
/// </summary>
public sealed class ShimmerGroupView : ContentView
{
    /// <summary>Identifies the shared sweep duration property, in milliseconds.</summary>
    public static readonly BindableProperty DurationMillisecondsProperty = BindableProperty.Create(
        nameof(DurationMilliseconds), typeof(long), typeof(ShimmerGroupView), 1200L,
        coerceValue: static (_, value) => SkeletonPolicy.Duration((long)value));

    /// <summary>Identifies the pause between shared sweeps, in milliseconds.</summary>
    public static readonly BindableProperty RepeatDelayMillisecondsProperty = BindableProperty.Create(
        nameof(RepeatDelayMilliseconds), typeof(long), typeof(ShimmerGroupView), 0L,
        coerceValue: static (_, value) => SkeletonPolicy.RepeatDelay((long)value));

    /// <summary>Identifies the per-child phase offset for cascading ripples, in milliseconds.</summary>
    public static readonly BindableProperty StaggerDelayMillisecondsProperty = BindableProperty.Create(
        nameof(StaggerDelayMilliseconds), typeof(long), typeof(ShimmerGroupView), 0L,
        coerceValue: static (_, value) => SkeletonPolicy.StaggerDelay((long)value));

    /// <summary>Identifies whether identically sized/styled skeleton blocks share one native shader and once-per-frame matrix.</summary>
    public static readonly BindableProperty UseSharedShaderProperty = BindableProperty.Create(
        nameof(UseSharedShader), typeof(bool), typeof(ShimmerGroupView), false);

    /// <summary>Shared cycle duration in milliseconds (clamped to 100–60,000 ms).</summary>
    public long DurationMilliseconds { get => (long)GetValue(DurationMillisecondsProperty); set => SetValue(DurationMillisecondsProperty, value); }

    /// <summary>Pause between shared cycles in milliseconds (clamped to 0–60,000 ms).</summary>
    public long RepeatDelayMilliseconds { get => (long)GetValue(RepeatDelayMillisecondsProperty); set => SetValue(RepeatDelayMillisecondsProperty, value); }

    /// <summary>Per-child stagger delay in milliseconds (0 keeps all descendants in lockstep).</summary>
    public long StaggerDelayMilliseconds { get => (long)GetValue(StaggerDelayMillisecondsProperty); set => SetValue(StaggerDelayMillisecondsProperty, value); }

    /// <summary>Whether matching descendant skeleton blocks share one native shader when <see cref="StaggerDelayMilliseconds"/> is 0.</summary>
    public bool UseSharedShader { get => (bool)GetValue(UseSharedShaderProperty); set => SetValue(UseSharedShaderProperty, value); }

    /// <summary>Snapshot of whether the shared native clock is currently ticking. Query on the UI thread for diagnostics.</summary>
    public bool IsClockRunning => Handler is Handlers.AndroidShimmerGroupHandler handler
                                  && handler.PlatformView?.IsClockRunning == true;
}
