using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Shimmer.NET.Helpers;

namespace Shimmer.NET.Drawables;

/// <summary>
/// Draws stacked rounded skeleton lines inside a multi-line <c>TextView</c>'s bounds, with a
/// shorter final line so multi-line auto-skeleton placeholders read like real paragraphs instead
/// of a single solid block.
/// </summary>
internal sealed class MultiLineSkeletonDrawable : Drawable
{
    private readonly Paint _paint = new(PaintFlags.AntiAlias);
    private readonly RectF _lineRect = new();
    private readonly int _lineCount;
    private readonly float _cornerRadiusPx;
    private readonly float _lineHeightPx;
    private readonly float _lastLineWidthFraction;
    private float _left;
    private float _top;
    private float _bottom;
    private float _width;
    private float _height;
    private bool _isRtl;
    private bool _disposed;

    public MultiLineSkeletonDrawable(
        Color color,
        int lineCount,
        float cornerRadiusPx,
        float lineHeightPx,
        float lastLineWidthFraction)
    {
        _paint.Color = color;
        _lineCount = Math.Max(1, lineCount);
        _cornerRadiusPx = Math.Max(0f, cornerRadiusPx);
        _lineHeightPx = Math.Max(0f, lineHeightPx);
        _lastLineWidthFraction = ShimmerMath.ClampLastLineWidthFraction(lastLineWidthFraction);
    }

    private MultiLineSkeletonDrawable(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    protected override void OnBoundsChange(Rect bounds)
    {
        base.OnBoundsChange(bounds);
        if (_disposed) return;

        _left = bounds.Left;
        _top = bounds.Top;
        _bottom = bounds.Bottom;
        _width = bounds.Width();
        _height = bounds.Height();
    }

    public override bool OnLayoutDirectionChanged(int layoutDirection)
    {
        bool isRtl = layoutDirection == (int)Android.Views.LayoutDirection.Rtl;
        if (isRtl == _isRtl) return false;
        _isRtl = isRtl;
        InvalidateSelf();
        return true;
    }

    public override void Draw(Canvas canvas)
    {
        if (_disposed) return;

        float width = _width;
        float height = _height;
        if (width <= 0f || height <= 0f) return;

        float left = _left;
        float top = _top;
        float bottom = _bottom;
        bool isRtl = _isRtl;

        int lines = _lineCount;
        float slotHeight = height / lines;
        float barHeight = _lineHeightPx > 0f
            ? Math.Min(_lineHeightPx, slotHeight * 0.78f)
            : slotHeight * 0.65f;
        barHeight = Math.Max(2f, Math.Min(barHeight, height));

        float verticalOffset = Math.Max(0f, (slotHeight - barHeight) * 0.5f);

        for (int i = 0; i < lines; i++)
        {
            float lineTop = top + i * slotHeight + verticalOffset;
            float lineBottom = Math.Min(bottom, lineTop + barHeight);
            float lineWidth = (lines > 1 && i == lines - 1) ? width * _lastLineWidthFraction : width;
            float lineLeft = isRtl ? left + (width - lineWidth) : left;
            float lineRight = lineLeft + lineWidth;

            _lineRect.Set(lineLeft, lineTop, lineRight, lineBottom);
            canvas.DrawRoundRect(_lineRect, _cornerRadiusPx, _cornerRadiusPx, _paint);
        }
    }

    public override void SetAlpha(int alpha)
    {
        if (_disposed) return;
        _paint.Alpha = Math.Clamp(alpha, 0, 255);
        InvalidateSelf();
    }

    public override void SetColorFilter(ColorFilter? colorFilter)
    {
        if (_disposed) return;
        _paint.SetColorFilter(colorFilter);
        InvalidateSelf();
    }

    public override int Opacity => (int)Format.Translucent;

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _paint.Dispose();
            _lineRect.Dispose();
        }
        base.Dispose(disposing);
    }
}
