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

Console.WriteLine($"{tests}/{tests} skeleton policy tests passed.");
