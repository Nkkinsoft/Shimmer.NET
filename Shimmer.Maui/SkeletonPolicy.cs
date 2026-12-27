namespace Shimmer.NET.Maui;

internal static class SkeletonPolicy
{
    internal static double Radius(double requested) =>
        double.IsFinite(requested) ? Math.Clamp(requested, 0, 4096) : 8;

    internal static long Duration(long requested) => Math.Clamp(requested, 100, 60_000);

    internal static bool ShouldAnimate(bool loading, bool forceReducedMotion, bool systemReducedMotion)
        => loading && !forceReducedMotion && !systemReducedMotion;
}
