using Shimmer.NET.Helpers;

var checks = 0;

Check(MathF.Abs(ShimmerMath.StaggeredProgress(0.5f, 0, 0.2f, 1.0f) - 0.5f) < 0.0001f, "index 0 unchanged");
Check(MathF.Abs(ShimmerMath.StaggeredProgress(0.5f, 1, 0.2f, 1.0f) - 0.3f) < 0.0001f, "index 1 offset");
Check(MathF.Abs(ShimmerMath.StaggeredProgress(0.1f, 1, 0.2f, 1.2f) - 1.1f) < 0.0001f, "negative wraps into range");
Check(ShimmerMath.StaggeredProgress(0.5f, 1, 0.2f, 0f) == 0f, "zero range returns zero");

var (s, c, e) = ShimmerMath.GradientStops(0.3f, 0.5f);
Check(s >= 0f && s < c && c < e && e <= 1f, "gradient stops strictly monotonic");
var (cs, cc, ce) = ShimmerMath.GradientStops(5f, 5f);
Check(cs == 0f && cc == 0.5f && ce == 1f, "out-of-range intensity/dropoff clamped");

Console.WriteLine($"PASS: {checks} Shimmer.NET host tests");

void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
    checks++;
}
