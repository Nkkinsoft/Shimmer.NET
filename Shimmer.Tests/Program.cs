using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;
using Shimmer.Sample;

var checks = 0;

// Frame statistics are intentionally pure .NET and validated independently of the phone.
var emptyStats = BenchmarkStatistics.Calculate([]);
Check(emptyStats.Count == 0 && emptyStats.MeanMs == 0, "empty frame sample has no measured data");
var stats = BenchmarkStatistics.Calculate([4_000_000, 1_000_000, 3_000_000, 2_000_000]);
Check(stats.Count == 4 && stats.MeanMs == 2.5 && stats.MedianMs == 2.5 && stats.P95Ms == 4 && stats.MaxMs == 4,
    "frame metrics sort, exact even median and nearest-rank p95");
var odd = BenchmarkStatistics.Calculate([5_000_000, 1_000_000, 2_000_000]);
Check(odd.MedianMs == 2, "odd median");
var percentile = BenchmarkStatistics.Calculate(Enumerable.Range(1, 20).Select(i => (long)i * 1_000_000).ToArray());
Check(percentile.P95Ms == 19 && percentile.MaxMs == 20, "nearest-rank p95 for 20 frames");
Check(!BenchmarkStatistics.MissesDeadline(9, 10) && BenchmarkStatistics.MissesDeadline(10, 10)
    && BenchmarkStatistics.MissesDeadline(11, 10), "OS deadline boundary");
Check(!BenchmarkStatistics.MissesDeadline(-1, 10) && !BenchmarkStatistics.MissesDeadline(10, -1),
    "unavailable duration or deadline isn't evidence of a miss");


// External clock lifecycle and delay invalidation policy.
for (int bits = 0; bits < 8; bits++)
{
    bool loading = (bits & 1) != 0, visible = (bits & 2) != 0, disposed = (bits & 4) != 0;
    Check(ShimmerMath.IsClockParticipant(loading, visible, disposed) == (bits == 3),
        $"clock participant truth table {bits}");
}
Check(!ShimmerMath.ProgressChangesPixels(0.5f, 0.5f), "identical progress does not redraw");
Check(ShimmerMath.ProgressChangesPixels(0.5f, 0.6f), "active sweep changes redraw");
Check(ShimmerMath.ProgressChangesPixels(1f, 1.01f), "delay entry erases prior shimmer");
Check(!ShimmerMath.ProgressChangesPixels(1.01f, 1.9f), "constant repeat-delay frames do not redraw");
Check(ShimmerMath.ProgressChangesPixels(1.9f, 0f), "delay exit redraws next sweep");
Check(ShimmerMath.ProgressChangesPixels(1.9f, 1f), "reverse delay exit redraws sweep");
int invalidations = 0;
float previous = 0f;
for (int tick = 1; tick <= 180; tick++)
{
    float next = tick / 120f; // 2s sweep, 1s constant delay at a simulated 60Hz
    if (ShimmerMath.ProgressChangesPixels(previous, next)) invalidations++;
    previous = next;
}
Check(invalidations == 121, "simulated 2s sweep + 1s delay requires 121 of 180 redraw requests");

// Standalone optimization uses the same pixel policy as external progress, but only for
// infinite delayed self-driven animators. Test all relevant lifecycle/timing gates.
Check(ShimmerMath.CanReuseStandaloneDelay(1000, -1, false, true), "infinite standalone delay can reuse pixels");
Check(!ShimmerMath.CanReuseStandaloneDelay(0, -1, false, true), "ordinary zero-delay animator unchanged");
Check(!ShimmerMath.CanReuseStandaloneDelay(1000, 0, false, true), "finite final callback unchanged");
Check(!ShimmerMath.CanReuseStandaloneDelay(1000, 3, false, true), "finite repeated callbacks unchanged");
Check(!ShimmerMath.CanReuseStandaloneDelay(1000, -1, true, true), "external clock owns invalidation");
Check(!ShimmerMath.CanReuseStandaloneDelay(1000, -1, false, false), "foreign animator callback unchanged");
Check(ShimmerMath.ProgressChangesPixels(float.NaN, 1.5f), "first callback redraws even if entering a delay");
Check(ShimmerMath.ProgressChangesPixels(1.5f, 1f), "reverse repeat-delay exit must redraw");
Check(ShimmerMath.ProgressChangesPixels(0f, 1.5f), "reverse repeat-delay entry must redraw");
Check(!ShimmerMath.ProgressChangesPixels(1.5f, 1.7f), "infinite standalone repeat delay does not redraw static pixels");

// StaggeredProgress
Near(ShimmerMath.StaggeredProgress(0.5f, 0, 0.2f, 1.0f), 0.5f, "index 0 unchanged");
Near(ShimmerMath.StaggeredProgress(0.5f, 1, 0.2f, 1.0f), 0.3f, "index 1 offset");
Near(ShimmerMath.StaggeredProgress(0.1f, 1, 0.2f, 1.2f), 1.1f, "negative wraps into range");
Check(ShimmerMath.StaggeredProgress(0.5f, 1, 0.2f, 0f) == 0f, "zero range returns zero");
Check(ShimmerMath.StaggeredProgress(0.5f, 1, 0.2f, -1f) == 0f, "negative range returns zero");
Check(ShimmerMath.StaggeredProgress(float.NaN, 1, 0.2f, 1f) == 0f, "NaN progress returns zero");
Check(ShimmerMath.StaggeredProgress(0.5f, 1, float.PositiveInfinity, 1f) == 0f, "infinite stagger returns zero");
Near(ShimmerMath.StaggeredProgress(1.5f, 0, 0f, 1.0f), 0.5f, "index 0 still wraps into range");
Near(ShimmerMath.StaggeredProgress(-0.2f, 0, 0f, 1.0f), 0.8f, "negative progress wraps positively for index 0");

// GradientStops
var (s, c, e) = ShimmerMath.GradientStops(0.3f, 0.5f);
Check(s >= 0f && s < c && c < e && e <= 1f, "gradient stops strictly monotonic");
var (cs, cc, ce) = ShimmerMath.GradientStops(5f, 5f);
Check(cs == 0f && cc == 0.5f && ce == 1f, "out-of-range intensity/dropoff clamped");
var (ns, nc, ne) = ShimmerMath.GradientStops(float.NaN, float.NaN);
Check(ns >= 0f && ns < nc && nc < ne && ne <= 1f, "NaN intensity/dropoff fall back to valid stops");
var (zs, zc, ze) = ShimmerMath.GradientStops(0f, 0f);
Check(zs < zc && zc < ze, "zero intensity/dropoff keeps strictly monotonic stops via 0.01 floor");

// Normalization helpers
Near(ShimmerMath.ClampUnit(0.4f, 0.3f), 0.4f, "ClampUnit preserves in-range");
Near(ShimmerMath.ClampUnit(-3f, 0.3f), 0f, "ClampUnit clamps below 0");
Near(ShimmerMath.ClampUnit(9f, 0.3f), 1f, "ClampUnit clamps above 1");
Near(ShimmerMath.ClampUnit(float.NaN, 0.3f), 0.3f, "ClampUnit falls back on NaN");
Check(ShimmerMath.ClampAlpha(-10) == 0 && ShimmerMath.ClampAlpha(300) == 255 && ShimmerMath.ClampAlpha(128) == 128, "ClampAlpha bounds");
Check(ShimmerMath.NormalizeDuration(0) == 1 && ShimmerMath.NormalizeDuration(-50) == 1 && ShimmerMath.NormalizeDuration(500) == 500, "NormalizeDuration");
Check(ShimmerMath.NormalizeRepeatDelay(-1) == 0 && ShimmerMath.NormalizeRepeatDelay(250) == 250, "NormalizeRepeatDelay");
Check(ShimmerMath.NormalizeRepeatCount(-5) == -1 && ShimmerMath.NormalizeRepeatCount(3) == 3, "NormalizeRepeatCount");
Near(ShimmerMath.NormalizeAngle(float.NaN), 20f, "NormalizeAngle rejects NaN");
Near(ShimmerMath.NormalizeAngle(float.PositiveInfinity), 20f, "NormalizeAngle rejects Infinity");
Near(ShimmerMath.NormalizeAngle(-45f), -45f, "NormalizeAngle accepts finite negative angle");
Near(ShimmerMath.ComputeAnimatedRange(1000, 500), 1.5f, "ComputeAnimatedRange 1000+500 = 1.5");
Near(ShimmerMath.ComputeAnimatedRange(0, 0), 1f, "ComputeAnimatedRange guards zero duration");

// ComputeEffectiveProgress (including Reverse + RepeatDelay symmetry)
Near(ShimmerMath.ComputeEffectiveProgress(0.5f, 1.5f, isReverseMode: false, isReversedIteration: false), 0.75f, "Restart mode linear progress");
Near(ShimmerMath.ComputeEffectiveProgress(0.8f, 1.5f, isReverseMode: false, isReversedIteration: false), 1.2f, "Restart mode enters delay tail");
Near(ShimmerMath.ComputeEffectiveProgress(0.5f, 2.0f, isReverseMode: true, isReversedIteration: false), 1.0f, "Reverse forward pass sweeps 0..1 before delay");
Check(ShimmerMath.ComputeEffectiveProgress(0.75f, 2.0f, isReverseMode: true, isReversedIteration: false) > 1f, "Reverse forward pass pauses at tail");
// On reversed iteration, Android drives fraction 1 -> 0; elapsed = (1 - fraction) * 2
Near(ShimmerMath.ComputeEffectiveProgress(1.0f, 2.0f, isReverseMode: true, isReversedIteration: true), 1.0f, "Reverse pass starts sweep at 1.0 (not in delay)");
Near(ShimmerMath.ComputeEffectiveProgress(0.75f, 2.0f, isReverseMode: true, isReversedIteration: true), 0.5f, "Reverse pass midpoint at 0.5");
Near(ShimmerMath.ComputeEffectiveProgress(0.5f, 2.0f, isReverseMode: true, isReversedIteration: true), 0.0f, "Reverse pass completes sweep at 0.0");
Check(ShimmerMath.ComputeEffectiveProgress(0.25f, 2.0f, isReverseMode: true, isReversedIteration: true) > 1f, "Reverse pass pauses at end of cycle");
Check(ShimmerMath.ComputeEffectiveProgress(float.NaN, 1.5f, true, true) == 0f, "Non-finite fraction returns 0");

// Pulse & Wave alpha math (including overshoot safety)
Check(ShimmerMath.ComputePulseAlpha(0f, 255) == 89, "Pulse alpha at edge ~35%");
Check(ShimmerMath.ComputePulseAlpha(0.5f, 255) == 255, "Pulse alpha at peak = 100%");
Check(ShimmerMath.ComputePulseAlpha(1f, 255) == 89, "Pulse alpha at end ~35%");
Check(ShimmerMath.ComputePulseAlpha(1.5f, 255) >= 0 && ShimmerMath.ComputePulseAlpha(-0.5f, 255) >= 0, "Overshoot interpolator never yields negative pulse alpha");
Check(ShimmerMath.ComputePulseAlpha(0.5f, 0) == 0, "Pulse respects externalAlpha = 0");
Check(ShimmerMath.ComputeWaveAlpha(0f, 255) == 76, "Wave alpha at trough ~30%");
Check(ShimmerMath.ComputeWaveAlpha(0.5f, 255) == 255, "Wave alpha at crest = 100%");
Check(ShimmerMath.ComputeWaveAlpha(1f, 255) == 76, "Wave alpha returns cleanly to trough");
Check(ShimmerMath.ComputeWaveAlpha(float.NaN, 255) >= 0, "Wave alpha handles NaN");

// Direction resolution & Sweep offsets
Check(ShimmerMath.ResolveDirection(4, isRtl: false) == 0, "StartToEnd resolves to LTR");
Check(ShimmerMath.ResolveDirection(4, isRtl: true) == 1, "StartToEnd resolves to RTL");
Check(ShimmerMath.ResolveDirection(5, isRtl: false) == 1, "EndToStart resolves to RTL in LTR");
Check(ShimmerMath.ResolveDirection(5, isRtl: true) == 0, "EndToStart resolves to LTR in RTL");
Check(ShimmerMath.ResolveDirection(99, isRtl: true) == 0, "Unknown direction falls back to LTR");

var (dx0, dy0) = ShimmerMath.ComputeSweepOffset(0f, 100f, 50f, 0);
Check(dx0 == -100f && dy0 == 0f, "LTR sweep starts at -width");
var (dxMid, dyMid) = ShimmerMath.ComputeSweepOffset(0.5f, 100f, 50f, 0);
Check(dxMid == 0f && dyMid == 0f, "LTR sweep centered at 0.5");
var (dxRtl, dyRtl) = ShimmerMath.ComputeSweepOffset(0f, 100f, 50f, 1);
Check(dxRtl == 100f && dyRtl == 0f, "RTL sweep starts at +width");
var (dxTtb, dyTtb) = ShimmerMath.ComputeSweepOffset(1f, 100f, 50f, 2);
Check(dxTtb == 0f && dyTtb == 50f, "TopToBottom sweep ends at +height");
var (dxBtt, dyBtt) = ShimmerMath.ComputeSweepOffset(0f, 100f, 50f, 3);
Check(dxBtt == 0f && dyBtt == 50f, "BottomToTop sweep starts at +height");
var (dxNan, dyNan) = ShimmerMath.ComputeSweepOffset(float.NaN, 100f, 50f, 0);
Check(dxNan == 0f && dyNan == 0f, "Sweep offset guards NaN");

// Seeded last-line width determinism & bounds
float f1 = ShimmerMath.ComputeSeededLastLineFraction(42, 0);
float f2 = ShimmerMath.ComputeSeededLastLineFraction(42, 0);
float f3 = ShimmerMath.ComputeSeededLastLineFraction(42, 1);
Check(f1 == f2, "Seeded last-line width is deterministic");
Check(MathF.Abs(f1 - f3) > 0.001f, "Adjacent seeded rows vary in width");
for (int i = 0; i < 64; i++)
{
    float w = ShimmerMath.ComputeSeededLastLineFraction(123, i);
    if (w < 0.40f || w > 0.85f) throw new InvalidOperationException($"Seeded width {w} out of [0.40, 0.85]");
}
Check(true, "64 seeded widths stay within [0.40, 0.85]");

// ShimmerPalette & ShimmerStyle
Check(Enum.GetValues<ShimmerStyle>().Length == 3, "ShimmerStyle has Sweep, Pulse, Wave");
foreach (var palette in Enum.GetValues<ShimmerPalette>())
{
    var light = ShimmerMath.GetPaletteArgb(palette, isDark: false);
    var dark = ShimmerMath.GetPaletteArgb(palette, isDark: true);
    Check(light.BaseArgb != light.HighlightArgb, $"{palette} light base != highlight");
    Check(dark.BaseArgb != dark.HighlightArgb, $"{palette} dark base != highlight");
    Check(light.BaseArgb != dark.BaseArgb, $"{palette} light != dark");
    Check((light.BaseArgb & unchecked((int)0xFF000000)) == unchecked((int)0xFF000000), $"{palette} light opaque");
    Check((dark.BaseArgb & unchecked((int)0xFF000000)) == unchecked((int)0xFF000000), $"{palette} dark opaque");
}

// CompositeAlpha (translucent base color + external cross-fade alpha during mask RepeatDelay)
Check(ShimmerMath.CompositeAlpha(255, 255) == 255, "CompositeAlpha full opaque");
Check(ShimmerMath.CompositeAlpha(0, 255) == 0, "CompositeAlpha transparent base stays 0");
Check(ShimmerMath.CompositeAlpha(255, 0) == 0, "CompositeAlpha zero external alpha yields 0");
Check(ShimmerMath.CompositeAlpha(128, 255) == 128, "CompositeAlpha preserves base alpha at full external");
Check(ShimmerMath.CompositeAlpha(128, 128) == 64, "CompositeAlpha multiplies half alphas");
Check(ShimmerMath.CompositeAlpha(300, -10) == 0, "CompositeAlpha clamps out-of-range inputs");

// ShouldReuseSharedMatrix (stale/direct Progress writes or non-zero bounds must not skip SetLocalMatrix)
Check(ShimmerMath.ShouldReuseSharedMatrix(true, true, true, 0.5f, 0.5f), "ShouldReuseSharedMatrix true when shared, applied, zero-origin, and matching progress");
Check(!ShimmerMath.ShouldReuseSharedMatrix(false, true, true, 0.5f, 0.5f), "ShouldReuseSharedMatrix false when not using shared shader");
Check(!ShimmerMath.ShouldReuseSharedMatrix(true, false, true, 0.5f, 0.5f), "ShouldReuseSharedMatrix false when matrix not externally applied");
Check(!ShimmerMath.ShouldReuseSharedMatrix(true, true, false, 0.5f, 0.5f), "ShouldReuseSharedMatrix false when bounds origin is non-zero");
Check(!ShimmerMath.ShouldReuseSharedMatrix(true, true, true, 0.5f, 0.25f), "ShouldReuseSharedMatrix false when progress differs from baked shared matrix");
Check(!ShimmerMath.ShouldReuseSharedMatrix(true, true, true, 0.5f, float.NaN), "ShouldReuseSharedMatrix false when shared matrix progress is NaN");

// ClampLastLineWidthFraction
Near(ShimmerMath.ClampLastLineWidthFraction(0.6f), 0.6f, "ClampLastLineWidthFraction preserves valid value");
Near(ShimmerMath.ClampLastLineWidthFraction(0.01f), 0.1f, "ClampLastLineWidthFraction clamps low value");
Near(ShimmerMath.ClampLastLineWidthFraction(2.5f), 1.0f, "ClampLastLineWidthFraction clamps high value");
Near(ShimmerMath.ClampLastLineWidthFraction(float.NaN), 0.6f, "ClampLastLineWidthFraction falls back on NaN");
Near(ShimmerMath.ClampLastLineWidthFraction(float.PositiveInfinity), 0.6f, "ClampLastLineWidthFraction falls back on Infinity");

Console.WriteLine($"PASS: {checks} Shimmer.NET host tests");

void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
    checks++;
}

void Near(float actual, float expected, string label)
    => Check(MathF.Abs(actual - expected) < 0.0005f, $"{label} (got {actual}, expected {expected})");
