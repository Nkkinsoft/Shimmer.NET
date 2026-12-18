using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Shimmer.NET.Widgets;

namespace Shimmer.NET.Helpers;

/// <summary>
/// A helper class that provides instant, code-behind skeleton generation for
/// common UI patterns (Profile, Post, List, Comment, Grid).
/// </summary>
public static class ShimmerPresets
{
    private const float DefaultCornerRadius = 8f;

    private static Color GetPlaceholderColor(Context context) => ShimmerTheme.GetPlaceholderColor(context);

    /// <summary>
    /// Creates a professional profile header skeleton, with a circular avatar and rounded
    /// text-line placeholders.
    /// </summary>
    public static ShimmerFrameLayout CreateProfile(Context context, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        var container = CreateBaseContainer(context);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(context, 16);
        layout.SetPadding(padding, padding, padding, padding);

        int avatarSize = Dp(context, 64);
        var avatar = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(avatarSize, avatarSize) };
        avatar.Background = CreatePlaceholderDrawable(context, ShapeType.Oval);

        var textContainer = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical, LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f) };
        textContainer.SetPadding(Dp(context, 16), 0, 0, 0);

        var line1 = CreateLine(context, Dp(context, 150), Dp(context, 20), cornerRadius);
        var line2 = CreateLine(context, Dp(context, 100), Dp(context, 15), cornerRadius);

        textContainer.AddView(line1);
        textContainer.AddView(line2);

        layout.AddView(avatar);
        layout.AddView(textContainer);
        container.AddView(layout);

        return container;
    }

    /// <summary>
    /// Creates a standard card skeleton with a rounded image and rounded text lines.
    /// </summary>
    public static ShimmerFrameLayout CreatePost(Context context, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        var container = CreateBaseContainer(context);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical };

        var image = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(context, 200)) };
        image.Background = CreatePlaceholderDrawable(context, ShapeType.Rectangle, cornerRadius);

        var content = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical };
        int padding = Dp(context, 16);
        content.SetPadding(padding, padding, padding, padding);
        content.AddView(CreateLine(context, -1, Dp(context, 15), cornerRadius));
        content.AddView(CreateLine(context, -1, Dp(context, 15), cornerRadius));
        content.AddView(CreateLine(context, Dp(context, 200), Dp(context, 15), cornerRadius));

        layout.AddView(image);
        layout.AddView(content);
        container.AddView(layout);

        return container;
    }

    /// <summary>
    /// Creates a vertical list of repeated post-card skeleton rows, synchronized with a
    /// <see cref="ShimmerGroup"/> so every row sweeps together.
    /// </summary>
    public static ShimmerGroup CreateList(Context context, int itemCount = 5, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));

        var group = new ShimmerGroup(context)
        {
            Orientation = Android.Widget.Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(-1, -2)
        };

        for (int i = 0; i < itemCount; i++)
        {
            group.AddView(CreatePost(context, cornerRadius));
        }

        return group;
    }

    /// <summary>
    /// Creates a comment/chat-row skeleton: a small circular avatar, a short author line, and
    /// <paramref name="lineCount"/> full-width body lines whose last line is shorter, like the
    /// ragged end of a real paragraph.
    /// </summary>
    public static ShimmerFrameLayout CreateComment(Context context, int lineCount = 2, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        if (lineCount < 1) throw new ArgumentOutOfRangeException(nameof(lineCount));

        var container = CreateBaseContainer(context);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(context, 8);
        layout.SetPadding(padding, padding, padding, padding);

        int avatarSize = Dp(context, 40);
        var avatar = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(avatarSize, avatarSize) };
        avatar.Background = CreatePlaceholderDrawable(context, ShapeType.Oval);

        var body = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical, LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f) };
        body.SetPadding(Dp(context, 12), 0, 0, 0);
        body.AddView(CreateLine(context, Dp(context, 96), Dp(context, 14), cornerRadius));
        AddParagraph(context, body, lineCount, Dp(context, 12), cornerRadius);

        layout.AddView(avatar);
        layout.AddView(body);
        container.AddView(layout);

        return container;
    }

    /// <summary>
    /// Creates a gallery/product-grid skeleton: <paramref name="rows"/> x <paramref name="columns"/>
    /// tiles, each a rounded image block with a caption line underneath. The whole grid is one
    /// <see cref="ShimmerFrameLayout"/>, so a single sweep crosses every tile.
    /// </summary>
    public static ShimmerFrameLayout CreateGrid(Context context, int columns = 2, int rows = 3, float tileHeightDp = 120f, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        if (columns < 1) throw new ArgumentOutOfRangeException(nameof(columns));
        if (rows < 0) throw new ArgumentOutOfRangeException(nameof(rows));
        if (!float.IsFinite(tileHeightDp) || tileHeightDp <= 0f) throw new ArgumentOutOfRangeException(nameof(tileHeightDp));

        var container = CreateBaseContainer(context);
        var grid = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical };
        int gap = Dp(context, 4);
        int tileHeight = Dp(context, tileHeightDp);

        for (int r = 0; r < rows; r++)
        {
            var row = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
            for (int c = 0; c < columns; c++)
            {
                var tile = new LinearLayout(context)
                {
                    Orientation = Android.Widget.Orientation.Vertical,
                    LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f)
                };
                tile.SetPadding(gap, gap, gap, gap);

                var image = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(-1, tileHeight) { BottomMargin = Dp(context, 8) } };
                image.Background = CreatePlaceholderDrawable(context, ShapeType.Rectangle, cornerRadius);
                tile.AddView(image);
                AddParagraph(context, tile, 1, Dp(context, 12), cornerRadius);

                row.AddView(tile);
            }
            grid.AddView(row);
        }

        container.AddView(grid);
        return container;
    }

    /// <summary>
    /// Creates a horizontal media/news row skeleton: a rounded-rectangle thumbnail on the leading
    /// side and a short ragged paragraph of headline lines beside it. The gutter and thumbnail are
    /// placed with start/end padding, so in RTL layouts (Arabic, Hebrew) the thumbnail naturally
    /// falls on the right. Ideal for article feeds and search-result lists.
    /// </summary>
    public static ShimmerFrameLayout CreateMediaRow(Context context, int lineCount = 3, float thumbnailSizeDp = 88f, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        if (lineCount < 1) throw new ArgumentOutOfRangeException(nameof(lineCount));
        if (!float.IsFinite(thumbnailSizeDp) || thumbnailSizeDp <= 0f) throw new ArgumentOutOfRangeException(nameof(thumbnailSizeDp));

        var container = CreateBaseContainer(context);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(context, 8);
        layout.SetPadding(padding, padding, padding, padding);

        int thumb = Dp(context, thumbnailSizeDp);
        var thumbnail = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(thumb, thumb) };
        thumbnail.Background = CreatePlaceholderDrawable(context, ShapeType.Rectangle, cornerRadius);

        var body = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical, LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f) };
        // Relative padding so the gutter sits on the correct side in RTL.
        body.SetPaddingRelative(Dp(context, 12), 0, 0, 0);
        AddParagraph(context, body, lineCount, Dp(context, 14), cornerRadius);

        layout.AddView(thumbnail);
        layout.AddView(body);
        container.AddView(layout);
        return container;
    }

    /// <summary>
    /// Creates a vertical list of repeated <see cref="CreateMediaRow"/> skeletons synchronized by a
    /// <see cref="ShimmerGroup"/>, so every article row sweeps together. The common layout for a
    /// news or search feed while it loads.
    /// </summary>
    public static ShimmerGroup CreateMediaList(Context context, int itemCount = 6, int lineCount = 3, float thumbnailSizeDp = 88f, float cornerRadius = DefaultCornerRadius)
    {
        ValidateArguments(context, cornerRadius);
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));

        var group = new ShimmerGroup(context)
        {
            Orientation = Android.Widget.Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(-1, -2)
        };

        for (int i = 0; i < itemCount; i++)
        {
            group.AddView(CreateMediaRow(context, lineCount, thumbnailSizeDp, cornerRadius));
        }

        return group;
    }

    /// <summary>
    /// Creates a horizontal row of rounded "chip" placeholders for a filter, tag or category bar.
    /// Chips are spaced with end margins, so the row reads correctly in RTL layouts too.
    /// </summary>
    public static ShimmerFrameLayout CreateChips(Context context, int count = 4, float chipWidthDp = 72f, float chipHeightDp = 32f, float cornerRadius = 16f)
    {
        ValidateArguments(context, cornerRadius);
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        if (!float.IsFinite(chipWidthDp) || chipWidthDp <= 0f) throw new ArgumentOutOfRangeException(nameof(chipWidthDp));
        if (!float.IsFinite(chipHeightDp) || chipHeightDp <= 0f) throw new ArgumentOutOfRangeException(nameof(chipHeightDp));

        var container = CreateBaseContainer(context);
        var row = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(context, 8);
        row.SetPadding(padding, padding, padding, padding);

        int w = Dp(context, chipWidthDp);
        int h = Dp(context, chipHeightDp);
        for (int i = 0; i < count; i++)
        {
            var chip = new View(context)
            {
                LayoutParameters = new LinearLayout.LayoutParams(w, h) { MarginEnd = Dp(context, 8) }
            };
            chip.Background = CreatePlaceholderDrawable(context, ShapeType.Rectangle, cornerRadius);
            row.AddView(chip);
        }

        container.AddView(row);
        return container;
    }

    // Full-width lines with a 60%-wide last line. Weights rather than a fixed dp width keep the
    // ragged edge proportional on any screen size.
    private static void AddParagraph(Context context, ViewGroup parent, int lineCount, int lineHeight, float cornerRadius)
    {
        for (int i = 0; i < lineCount - 1; i++)
        {
            parent.AddView(CreateLine(context, -1, lineHeight, cornerRadius));
        }

        var lastRow = new LinearLayout(context)
        {
            Orientation = Android.Widget.Orientation.Horizontal,
            WeightSum = 1f,
            LayoutParameters = new LinearLayout.LayoutParams(-1, -2)
        };
        var last = CreateLine(context, 0, lineHeight, cornerRadius);
        ((LinearLayout.LayoutParams)last.LayoutParameters!).Weight = 0.6f;
        lastRow.AddView(last);
        parent.AddView(lastRow);
    }

    private static ShimmerFrameLayout CreateBaseContainer(Context context)
    {
        var shimmer = new ShimmerFrameLayout(context)
        {
            LayoutParameters = new ViewGroup.LayoutParams(-1, -2),
            IsLoading = true
        };
        // Overlay mode would paint the base color over the whole container and hide the
        // placeholder shapes; mask mode with the base color kept repaints only the shapes.
        shimmer.ShimmerDrawable.MaskUsesBaseColor = true;
        shimmer.ShimmerDrawable.UseMask = true;
        int padding = Dp(context, 8);
        shimmer.SetPadding(padding, padding, padding, padding);
        return shimmer;
    }

    private static View CreateLine(Context context, int width, int height, float cornerRadius)
    {
        var view = new View(context)
        {
            LayoutParameters = new LinearLayout.LayoutParams(width, height) { BottomMargin = Dp(context, 8) }
        };
        view.Background = CreatePlaceholderDrawable(context, ShapeType.Rectangle, cornerRadius);
        return view;
    }

    private static GradientDrawable CreatePlaceholderDrawable(Context context, ShapeType shape, float cornerRadius = 0f)
    {
        var drawable = new GradientDrawable();
        drawable.SetShape(shape);
        drawable.SetColor(GetPlaceholderColor(context));
        if (shape == ShapeType.Rectangle && cornerRadius > 0f)
        {
            drawable.SetCornerRadius(Dp(context, cornerRadius));
        }
        return drawable;
    }

    private static int Dp(Context context, float value) => ShimmerTheme.Dp(context, value);

    private static void ValidateArguments(Context context, float cornerRadius)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!float.IsFinite(cornerRadius) || cornerRadius < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerRadius));
        }
    }
}
