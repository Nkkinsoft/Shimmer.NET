namespace Shimmer.Sample;

/// <summary>Report only measured frame durations, not inferred display FPS or dropped frames.</summary>
internal readonly record struct BenchmarkStatistics(int Count, double MeanMs, double MedianMs, double P95Ms, double MaxMs)
{
    internal static BenchmarkStatistics Calculate(Span<long> nanoseconds)
    {
        if (nanoseconds.IsEmpty) return default;
        nanoseconds.Sort();
        double sum = 0;
        foreach (long ns in nanoseconds) sum += ns;
        int p95 = (int)Math.Ceiling(nanoseconds.Length * 0.95) - 1;
        int middle = nanoseconds.Length / 2;
        double median = nanoseconds.Length % 2 == 0
            ? nanoseconds[middle - 1] / 2.0 + nanoseconds[middle] / 2.0
            : nanoseconds[middle];
        return new(nanoseconds.Length, sum / nanoseconds.Length / 1e6,
            median / 1e6, nanoseconds[p95] / 1e6, nanoseconds[^1] / 1e6);
    }

    // Android defines a hit as totalDuration < deadline. When the OS doesn't expose
    // a deadline, use the display interval and report those estimates separately.
    internal static bool MissesDeadline(long duration, long deadline)
        => duration >= 0 && deadline > 0 && duration >= deadline;
}
