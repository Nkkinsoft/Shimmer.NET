using Shimmer.NET.Drawables;

namespace Shimmer.NET.Widgets;

/// <summary>
/// Internal abstraction shared by all bundled shimmer host views
/// (<see cref="ShimmerFrameLayout"/>, <see cref="ShimmerTextView"/>, <see cref="ShimmerImageView"/>)
/// so <see cref="ShimmerGroup"/> and <see cref="ShimmerRecyclerView"/> can synchronize any of them
/// without per-type branching.
/// </summary>
internal interface IShimmerHost
{
    ShimmerDrawable ShimmerDrawable { get; }
    int HostWidth { get; }
    int HostHeight { get; }
    bool IsHostDisposed { get; }
}
