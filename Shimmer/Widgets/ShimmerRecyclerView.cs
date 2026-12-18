using Android.Content;
using Android.Runtime;
using Android.Util;
using Android.Views;
using AndroidX.RecyclerView.Widget;

namespace Shimmer.NET.Widgets;

/// <summary>
/// A specialized RecyclerView that simplifies showing a shimmer loading state.
/// Use ShowLoading(layoutId, count) to display shimmering placeholders.
/// </summary>
[Register("shimmer.net.widgets.ShimmerRecyclerView")]
public class ShimmerRecyclerView : RecyclerView
{
    private Adapter? _originalAdapter;
    private ShimmerAdapter? _shimmerAdapter;

    public ShimmerRecyclerView(Context context) : base(context) { }
    public ShimmerRecyclerView(Context context, IAttributeSet attrs) : base(context, attrs) { }
    public ShimmerRecyclerView(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr) { }

    // Required so the .NET-for-Android runtime can activate a managed peer for an existing
    // Java-side instance (e.g. XML layout inflation calls the Java constructor directly, which
    // then needs to marshal back to this managed type via this constructor). Without it,
    // inflation fails with "Could not activate JNI Handle ... as managed type".
    protected ShimmerRecyclerView(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    /// <summary>
    /// Displays a shimmering loading state using the specified layout.
    /// </summary>
    /// <param name="loadingLayoutId">The layout resource ID to use as a placeholder.</param>
    /// <param name="itemCount">How many placeholders to show.</param>
    public void ShowLoading(int loadingLayoutId, int itemCount = 10)
    {
        if (loadingLayoutId <= 0) throw new ArgumentOutOfRangeException(nameof(loadingLayoutId));
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));

        var currentAdapter = GetAdapter();
        if (currentAdapter is not ShimmerAdapter)
        {
            _originalAdapter = currentAdapter;
        }

        var previousShimmerAdapter = _shimmerAdapter;
        _shimmerAdapter = new ShimmerAdapter(loadingLayoutId, itemCount);
        SetAdapter(_shimmerAdapter);
        previousShimmerAdapter?.Dispose();
    }

    /// <summary>
    /// Hides the loading state and restores the original adapter.
    /// </summary>
    public void HideLoading()
    {
        var shimmerAdapter = _shimmerAdapter;
        if (ReferenceEquals(GetAdapter(), shimmerAdapter))
        {
            SetAdapter(_originalAdapter);
        }

        // If the caller already installed a real adapter, leave it in place and only release
        // our placeholder adapter. This makes both common orderings safe:
        // HideLoading(); SetAdapter(real) and SetAdapter(real); HideLoading().
        _shimmerAdapter = null;
        _originalAdapter = null;
        shimmerAdapter?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var shimmerAdapter = _shimmerAdapter;
            if (ReferenceEquals(GetAdapter(), shimmerAdapter))
            {
                SetAdapter(null);
            }

            _shimmerAdapter = null;
            _originalAdapter = null;
            shimmerAdapter?.Dispose();
        }

        base.Dispose(disposing);
    }

    private class ShimmerAdapter : Adapter
    {
        private readonly int _layoutId;
        private readonly int _count;

        public ShimmerAdapter(int layoutId, int count)
        {
            _layoutId = layoutId;
            _count = count;
        }

        public override int ItemCount => _count;

        public override void OnBindViewHolder(ViewHolder holder, int position)
        {
            // No data binding needed for shimmer placeholders
        }

        public override ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!.Inflate(_layoutId, parent, false);
            return new ShimmerViewHolder(view!);
        }

        private class ShimmerViewHolder : ViewHolder
        {
            public ShimmerViewHolder(View itemView) : base(itemView) { }
        }
    }
}
