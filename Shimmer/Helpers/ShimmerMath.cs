namespace Shimmer.NET.Helpers;

/// <summary>
/// Pure-C# shimmer timing and gradient math shared by Android widgets and host tests.
/// </summary>
internal static class ShimmerMath
{
    internal static float StaggeredProgress(float progress, int index, float stagger, float range)
    {
        if (range <= 0f) return 0f;
        float shifted = (progress - index * stagger) % range;
        return shifted < 0f ? shifted + range : shifted;
    }

    internal static (float Start, float Center, float End) GradientStops(float intensity, float dropoff)
    {
        float clampedIntensity = Math.Clamp(intensity, 0f, 1f);
        float clampedDropoff = Math.Clamp(dropoff, 0.01f, 1f);
        float start = Math.Max((1f - clampedIntensity - clampedDropoff) / 2f, 0f);
        float center = 0.5f;
        float end = Math.Min((1f + clampedIntensity + clampedDropoff) / 2f, 1f);
        return (start, center, end);
    }
}
