using Shimmer.NET.Maui;

int tests = 0;
void Check(bool condition, string name)
{
    tests++;
    if (!condition) throw new InvalidOperationException(name);
}

foreach (bool loading in new[] { false, true })
foreach (bool force in new[] { false, true })
foreach (bool system in new[] { false, true })
    Check(SkeletonPolicy.ShouldAnimate(loading, force, system) == (loading && !force && !system),
          $"Motion policy: {loading}/{force}/{system}");

foreach ((double input, double expected) in new[] {
    (-1d, 0d), (0d, 0d), (8d, 8d), (4096d, 4096d),
    (double.MaxValue, 4096d), (double.NaN, 8d), (double.PositiveInfinity, 8d),
    (double.NegativeInfinity, 8d) })
    Check(SkeletonPolicy.Radius(input) == expected, $"Radius {input}");

foreach ((long input, long expected) in new[] {
    (long.MinValue, 100L), (0L, 100L), (100L, 100L), (1200L, 1200L),
    (60_000L, 60_000L), (long.MaxValue, 60_000L) })
    Check(SkeletonPolicy.Duration(input) == expected, $"Duration {input}");

foreach ((long input, long expected) in new[] {
    (long.MinValue, 0L), (-5L, 0L), (0L, 0L), (500L, 500L),
    (60_000L, 60_000L), (long.MaxValue, 60_000L) })
    Check(SkeletonPolicy.RepeatDelay(input) == expected, $"RepeatDelay {input}");

foreach ((long input, long expected) in new[] {
    (long.MinValue, 0L), (-10L, 0L), (0L, 0L), (75L, 75L),
    (60_000L, 60_000L), (long.MaxValue, 60_000L) })
    Check(SkeletonPolicy.StaggerDelay(input) == expected, $"StaggerDelay {input}");

foreach ((long input, long expected) in new[] {
    (long.MinValue, 0L), (-1L, 0L), (0L, 0L), (200L, 200L),
    (2_000L, 2_000L), (long.MaxValue, 2_000L) })
    Check(SkeletonPolicy.TransitionDuration(input) == expected, $"TransitionDuration {input}");

foreach ((double input, double expected) in new[] {
    (-45d, -45d), (0d, 0d), (20d, 20d), (360d, 360d),
    (double.NaN, 20d), (double.PositiveInfinity, 20d), (double.NegativeInfinity, 20d) })
    Check(SkeletonPolicy.Angle(input) == expected, $"Angle {input}");

foreach ((double input, double fallback, double expected) in new[] {
    (-0.5d, 0.3d, 0d), (0d, 0.3d, 0d), (0.3d, 0.3d, 0.3d), (1d, 0.5d, 1d),
    (2.5d, 0.5d, 1d), (double.NaN, 0.3d, 0.3d), (double.PositiveInfinity, 0.5d, 0.5d) })
    Check(SkeletonPolicy.Unit(input, fallback) == expected, $"Unit {input}/{fallback}");

Console.WriteLine($"{tests}/{tests} skeleton policy tests passed.");
