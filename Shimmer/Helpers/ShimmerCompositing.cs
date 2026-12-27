using Android.Graphics;
using Android.Views;
using Shimmer.NET.Drawables;

namespace Shimmer.NET.Helpers;

/// <summary>
/// Shared overlay/mask compositing logic for views that own a <see cref="ShimmerDrawable"/>
/// directly (<c>ShimmerFrameLayout</c>, <c>ShimmerTextView</c>, <c>ShimmerImageView</c>).
/// Overlay mode just draws the shimmer on top of the base content; mask mode uses a
/// <see cref="Canvas.SaveLayer(float, float, float, float, Paint?)"/> + <see cref="PorterDuff.Mode.SrcIn"/>
/// pass so the shimmer only paints over pixels the base content already occupies - which means
/// mask mode only shows anything when the view already has visible content/background to mask
/// onto (e.g. it's a no-op look-wise over an empty ImageView with no image and no background).
/// </summary>
internal static class ShimmerCompositing
{
    // Reused across every Draw() call instead of allocating a new PorterDuffXfermode per frame.
    private static readonly PorterDuffXfermode SrcInXfermode = new(PorterDuff.Mode.SrcIn);

    /// <param name="scrollX">The view's current <see cref="View.ScrollX"/>, cached by the caller.</param>
    /// <param name="scrollY">The view's current <see cref="View.ScrollY"/>, cached by the caller.</param>
    public static void Draw(View view, Canvas canvas, ShimmerDrawable shimmerDrawable, Action<Canvas> drawBase, int scrollX, int scrollY)
    {
        if (!shimmerDrawable.IsLoading || !shimmerDrawable.UseMask)
        {
            drawBase(canvas);
            if (shimmerDrawable.IsLoading && shimmerDrawable.Alpha > 0)
            {
                DrawShimmer(canvas, shimmerDrawable, scrollX, scrollY);
            }
            return;
        }

        // Reuse the drawable's cached bounds dimensions instead of calling view.Width/Height over
        // JNI every frame; fall back to view dimensions only before bounds have been assigned.
        float width = shimmerDrawable.CachedWidth;
        float height = shimmerDrawable.CachedHeight;
        if (width <= 0f || height <= 0f)
        {
            width = view.Width;
            height = view.Height;
            if (width <= 0f || height <= 0f)
            {
                drawBase(canvas);
                return;
            }
        }

        // The canvas View.Draw receives is already translated by (-ScrollX, -ScrollY), so the
        // visible area starts at the scroll offset, not at 0.
        int saveCount = canvas.SaveLayer(scrollX, scrollY, scrollX + width, scrollY + height, null);
        var paint = shimmerDrawable.ShimmerPaint;
        var oldXfermode = paint.Xfermode;
        try
        {
            drawBase(canvas);
            paint.SetXfermode(SrcInXfermode);
            DrawShimmer(canvas, shimmerDrawable, scrollX, scrollY);
        }
        finally
        {
            paint.SetXfermode(oldXfermode);
            canvas.RestoreToCount(saveCount);
        }
    }

    // Keeps the shimmer pinned to the visible area of a scrolled view (e.g. a horizontally
    // scrolled single-line TextView) instead of scrolling away with the content.
    private static void DrawShimmer(Canvas canvas, ShimmerDrawable shimmerDrawable, int scrollX, int scrollY)
    {
        if (scrollX == 0 && scrollY == 0)
        {
            shimmerDrawable.Draw(canvas);
            return;
        }

        int saveCount = canvas.Save();
        try
        {
            canvas.Translate(scrollX, scrollY);
            shimmerDrawable.Draw(canvas);
        }
        finally
        {
            canvas.RestoreToCount(saveCount);
        }
    }
}
