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
        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);

        var container = CreateBaseContainer(context, density);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(density, 16);
        layout.SetPadding(padding, padding, padding, padding);

        int avatarSize = Dp(density, 64);
        var avatar = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(avatarSize, avatarSize) };
        avatar.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Oval, 0);

        var textContainer = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical, LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f) };
        textContainer.SetPaddingRelative(Dp(density, 16), 0, 0, 0);

        int lineGap = Dp(density, 8);
        var line1 = CreateLine(context, placeholderColor, Dp(density, 150), Dp(density, 20), cornerPx, lineGap);
        var line2 = CreateLine(context, placeholderColor, Dp(density, 100), Dp(density, 15), cornerPx, lineGap);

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
        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);

        return CreatePostCore(context, density, placeholderColor, cornerPx);
    }

    private static ShimmerFrameLayout CreatePostCore(Context context, float density, Color placeholderColor, int cornerPx)
    {
        var container = CreateBaseContainer(context, density);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical };

        var image = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(density, 200)) };
        image.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Rectangle, cornerPx);

        var content = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical };
        int padding = Dp(density, 16);
        int lineHeight = Dp(density, 15);
        int lineGap = Dp(density, 8);
        content.SetPadding(padding, padding, padding, padding);
        content.AddView(CreateLine(context, placeholderColor, -1, lineHeight, cornerPx, lineGap));
        content.AddView(CreateLine(context, placeholderColor, -1, lineHeight, cornerPx, lineGap));
        content.AddView(CreateLine(context, placeholderColor, Dp(density, 200), lineHeight, cornerPx, lineGap));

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

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);

        var group = new ShimmerGroup(context)
        {
            Orientation = Android.Widget.Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(-1, -2)
        };

        for (int i = 0; i < itemCount; i++)
        {
            group.AddView(CreatePostCore(context, density, placeholderColor, cornerPx));
        }

        return group;
    }

    /// <summary>
    /// Creates a comment/chat-row skeleton: a small circular avatar, a short author line, and
    /// <paramref name="lineCount"/> full-width body lines whose last line is shorter, like the
    /// ragged end of a real paragraph.
    /// </summary>
    public static ShimmerFrameLayout CreateComment(Context context, int lineCount = 2, float cornerRadius = DefaultCornerRadius)
        => CreateCommentCore(context, lineCount, cornerRadius, lastLineWeight: 0.6f);

    /// <summary>
    /// Creates a comment/chat-row skeleton whose final body line width varies deterministically
    /// from <paramref name="seed"/> (in the 40%–85% range) so repeated rows look organic.
    /// </summary>
    public static ShimmerFrameLayout CreateComment(Context context, int lineCount, float cornerRadius, int seed)
        => CreateCommentCore(context, lineCount, cornerRadius, ShimmerMath.ComputeSeededLastLineFraction(seed));

    private static ShimmerFrameLayout CreateCommentCore(Context context, int lineCount, float cornerRadius, float lastLineWeight)
    {
        ValidateArguments(context, cornerRadius);
        if (lineCount < 1) throw new ArgumentOutOfRangeException(nameof(lineCount));

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);
        int lineGap = Dp(density, 8);

        var container = CreateBaseContainer(context, density);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(density, 8);
        layout.SetPadding(padding, padding, padding, padding);

        int avatarSize = Dp(density, 40);
        var avatar = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(avatarSize, avatarSize) };
        avatar.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Oval, 0);

        var body = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical, LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f) };
        body.SetPaddingRelative(Dp(density, 12), 0, 0, 0);
        body.AddView(CreateLine(context, placeholderColor, Dp(density, 96), Dp(density, 14), cornerPx, lineGap));
        AddParagraph(context, body, placeholderColor, lineCount, Dp(density, 12), cornerPx, lineGap, lastLineWeight);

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
        => CreateGridCore(context, columns, rows, tileHeightDp, cornerRadius, seed: null);

    /// <summary>
    /// Creates a gallery/product-grid skeleton whose per-tile caption widths vary deterministically
    /// from <paramref name="seed"/> (in the 40%–85% range).
    /// </summary>
    public static ShimmerFrameLayout CreateGrid(Context context, int columns, int rows, float tileHeightDp, float cornerRadius, int seed)
        => CreateGridCore(context, columns, rows, tileHeightDp, cornerRadius, seed);

    private static ShimmerFrameLayout CreateGridCore(Context context, int columns, int rows, float tileHeightDp, float cornerRadius, int? seed)
    {
        ValidateArguments(context, cornerRadius);
        if (columns < 1) throw new ArgumentOutOfRangeException(nameof(columns));
        if (rows < 0) throw new ArgumentOutOfRangeException(nameof(rows));
        if (!float.IsFinite(tileHeightDp) || tileHeightDp <= 0f) throw new ArgumentOutOfRangeException(nameof(tileHeightDp));

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);

        var container = CreateBaseContainer(context, density);
        var grid = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical };
        int gap = Dp(density, 4);
        int tileHeight = Dp(density, tileHeightDp);
        int bottomMargin = Dp(density, 8);
        int captionHeight = Dp(density, 12);

        int tileIndex = 0;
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

                var image = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(-1, tileHeight) { BottomMargin = bottomMargin } };
                image.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Rectangle, cornerPx);
                tile.AddView(image);
                float captionWeight = seed.HasValue
                    ? ShimmerMath.ComputeSeededLastLineFraction(seed.Value, tileIndex++)
                    : 0.6f;
                AddParagraph(context, tile, placeholderColor, 1, captionHeight, cornerPx, bottomMargin, captionWeight);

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

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        return CreateMediaRowCore(context, density, placeholderColor, lineCount, thumbnailSizeDp, Dp(density, cornerRadius), lastLineWeight: 0.6f);
    }

    /// <summary>
    /// Creates a horizontal media/news row skeleton whose final headline line width varies
    /// deterministically from <paramref name="seed"/> (in the 40%–85% range).
    /// </summary>
    public static ShimmerFrameLayout CreateMediaRow(Context context, int lineCount, float thumbnailSizeDp, float cornerRadius, int seed)
    {
        ValidateArguments(context, cornerRadius);
        if (lineCount < 1) throw new ArgumentOutOfRangeException(nameof(lineCount));
        if (!float.IsFinite(thumbnailSizeDp) || thumbnailSizeDp <= 0f) throw new ArgumentOutOfRangeException(nameof(thumbnailSizeDp));

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        return CreateMediaRowCore(
            context, density, placeholderColor, lineCount, thumbnailSizeDp, Dp(density, cornerRadius),
            ShimmerMath.ComputeSeededLastLineFraction(seed));
    }

    private static ShimmerFrameLayout CreateMediaRowCore(
        Context context, float density, Color placeholderColor,
        int lineCount, float thumbnailSizeDp, int cornerPx, float lastLineWeight)
    {
        var container = CreateBaseContainer(context, density);
        var layout = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(density, 8);
        layout.SetPadding(padding, padding, padding, padding);

        int thumb = Dp(density, thumbnailSizeDp);
        var thumbnail = new View(context) { LayoutParameters = new LinearLayout.LayoutParams(thumb, thumb) };
        thumbnail.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Rectangle, cornerPx);

        var body = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Vertical, LayoutParameters = new LinearLayout.LayoutParams(0, -2, 1f) };
        // Relative padding so the gutter sits on the correct side in RTL.
        body.SetPaddingRelative(Dp(density, 12), 0, 0, 0);
        AddParagraph(context, body, placeholderColor, lineCount, Dp(density, 14), cornerPx, Dp(density, 8), lastLineWeight);

        layout.AddView(thumbnail);
        layout.AddView(body);
        container.AddView(layout);
        return container;
    }

    /// <summary>
    /// Creates a vertical list of repeated <see cref="CreateMediaRow(Context, int, float, float)"/> skeletons synchronized by a
    /// <see cref="ShimmerGroup"/>, so every article row sweeps together. The common layout for a
    /// news or search feed while it loads.
    /// </summary>
    public static ShimmerGroup CreateMediaList(Context context, int itemCount = 6, int lineCount = 3, float thumbnailSizeDp = 88f, float cornerRadius = DefaultCornerRadius)
        => CreateMediaListCore(context, itemCount, lineCount, thumbnailSizeDp, cornerRadius, seed: null);

    /// <summary>
    /// Creates a vertical list of repeated media rows whose final headline line widths vary
    /// deterministically per row from <paramref name="seed"/> for an organic feed silhouette.
    /// </summary>
    public static ShimmerGroup CreateMediaList(Context context, int itemCount, int lineCount, float thumbnailSizeDp, float cornerRadius, int seed)
        => CreateMediaListCore(context, itemCount, lineCount, thumbnailSizeDp, cornerRadius, seed);

    private static ShimmerGroup CreateMediaListCore(
        Context context, int itemCount, int lineCount, float thumbnailSizeDp, float cornerRadius, int? seed)
    {
        ValidateArguments(context, cornerRadius);
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));
        if (lineCount < 1) throw new ArgumentOutOfRangeException(nameof(lineCount));
        if (!float.IsFinite(thumbnailSizeDp) || thumbnailSizeDp <= 0f) throw new ArgumentOutOfRangeException(nameof(thumbnailSizeDp));

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);

        var group = new ShimmerGroup(context)
        {
            Orientation = Android.Widget.Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(-1, -2)
        };

        for (int i = 0; i < itemCount; i++)
        {
            float lastLineWeight = seed.HasValue ? ShimmerMath.ComputeSeededLastLineFraction(seed.Value, i) : 0.6f;
            group.AddView(CreateMediaRowCore(context, density, placeholderColor, lineCount, thumbnailSizeDp, cornerPx, lastLineWeight));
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

        float density = ShimmerTheme.GetDensity(context);
        Color placeholderColor = GetPlaceholderColor(context);
        int cornerPx = Dp(density, cornerRadius);

        var container = CreateBaseContainer(context, density);
        var row = new LinearLayout(context) { Orientation = Android.Widget.Orientation.Horizontal };
        int padding = Dp(density, 8);
        row.SetPadding(padding, padding, padding, padding);

        int w = Dp(density, chipWidthDp);
        int h = Dp(density, chipHeightDp);
        int marginEnd = Dp(density, 8);
        for (int i = 0; i < count; i++)
        {
            var chip = new View(context)
            {
                LayoutParameters = new LinearLayout.LayoutParams(w, h) { MarginEnd = marginEnd }
            };
            chip.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Rectangle, cornerPx);
            row.AddView(chip);
        }

        container.AddView(row);
        return container;
    }

    // Full-width lines with a ragged last line. Weights rather than a fixed dp width keep the
    // ragged edge proportional on any screen size.
    private static void AddParagraph(
        Context context, ViewGroup parent, Color placeholderColor,
        int lineCount, int lineHeight, int cornerPx, int lineGap, float lastLineWeight)
    {
        for (int i = 0; i < lineCount - 1; i++)
        {
            parent.AddView(CreateLine(context, placeholderColor, -1, lineHeight, cornerPx, lineGap));
        }

        var lastRow = new LinearLayout(context)
        {
            Orientation = Android.Widget.Orientation.Horizontal,
            WeightSum = 1f,
            LayoutParameters = new LinearLayout.LayoutParams(-1, -2)
        };
        var last = CreateLine(context, placeholderColor, 0, lineHeight, cornerPx, lineGap);
        ((LinearLayout.LayoutParams)last.LayoutParameters!).Weight = lastLineWeight;
        lastRow.AddView(last);
        parent.AddView(lastRow);
    }

    private static ShimmerFrameLayout CreateBaseContainer(Context context, float density)
    {
        var shimmer = new ShimmerFrameLayout(context)
        {
            LayoutParameters = new ViewGroup.LayoutParams(-1, -2)
        };
        // Overlay mode would paint the base color over the whole container and hide the
        // placeholder shapes; mask mode with the base color kept repaints only the shapes.
        shimmer.ShimmerDrawable.SetMaskOptions(useMask: true, maskUsesBaseColor: true);
        // Set Loading without spawning a 300ms fade-in animator for a brand-new placeholder.
        shimmer.SetState(ShimmerState.Loading, animate: false);
        int padding = Dp(density, 8);
        shimmer.SetPadding(padding, padding, padding, padding);
        return shimmer;
    }

    private static View CreateLine(Context context, Color placeholderColor, int width, int height, int cornerPx, int bottomMargin)
    {
        var view = new View(context)
        {
            LayoutParameters = new LinearLayout.LayoutParams(width, height) { BottomMargin = bottomMargin }
        };
        view.Background = CreatePlaceholderDrawable(placeholderColor, ShapeType.Rectangle, cornerPx);
        return view;
    }

    private static GradientDrawable CreatePlaceholderDrawable(Color placeholderColor, ShapeType shape, int cornerPx)
    {
        var drawable = new GradientDrawable();
        drawable.SetShape(shape);
        drawable.SetColor(placeholderColor);
        if (shape == ShapeType.Rectangle && cornerPx > 0)
        {
            drawable.SetCornerRadius(cornerPx);
        }
        return drawable;
    }

    private static int Dp(float density, float value) => ShimmerTheme.DpFromDensity(density, value);

    private static void ValidateArguments(Context context, float cornerRadius)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!float.IsFinite(cornerRadius) || cornerRadius < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerRadius));
        }
    }
}
