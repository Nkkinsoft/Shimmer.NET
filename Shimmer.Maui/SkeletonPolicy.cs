namespace Shimmer.NET.Maui;

internal static class SkeletonPolicy
{
    internal static double Radius(double requested) =>
        double.IsFinite(requested) ? Math.Clamp(requested, 0, 4096) : 8;

    internal static long Duration(long requested) => Math.Clamp(requested, 100, 60_000);

    internal static long RepeatDelay(long requested) => Math.Clamp(requested, 0, 60_000);

    internal static long StaggerDelay(long requested) => Math.Clamp(requested, 0, 60_000);

    internal static long TransitionDuration(long requested) => Math.Clamp(requested, 0, 2_000);

    internal static double Angle(double requested) =>
        double.IsFinite(requested) ? requested : 20d;

    internal static double Unit(double requested, double fallback) =>
        double.IsFinite(requested) ? Math.Clamp(requested, 0d, 1d) : fallback;

    internal static bool ShouldAnimate(bool loading, bool forceReducedMotion, bool systemReducedMotion)
        => loading && !forceReducedMotion && !systemReducedMotion;
}
