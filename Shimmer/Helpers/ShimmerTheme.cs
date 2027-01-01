using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Provider;
using Android.Util;
using Shimmer.NET.Drawables;

namespace Shimmer.NET.Helpers;

/// <summary>
/// Shared dark-mode detection and theme-aware color defaults used by
/// <see cref="ShimmerPresets"/> and <see cref="Shimmer.NET.Widgets.ShimmerFrameLayout"/>.
/// </summary>
internal static class ShimmerTheme
{
    private static readonly Color DarkErrorContentColor = new(0xB0, 0xB0, 0xB0);
    private static readonly Color DarkAccentColor = new(0x64, 0xB5, 0xF6);
    private static readonly Color LightAccentColor = new(0x21, 0x96, 0xF3);
    private static readonly Color DarkPlaceholderColor = new(0x42, 0x42, 0x42);
    private static readonly Color LightPlaceholderColor = new(0xE0, 0xE0, 0xE0);
    private static readonly Color DarkBaseColor = new(0x3A, 0x3A, 0x3A);
    private static readonly Color DarkHighlightColor = new(0x4F, 0x4F, 0x4F);

    public static bool IsDarkMode(Context context)
    {
        var uiMode = context.Resources?.Configuration?.UiMode;
        if (uiMode == null) return false;
        return (uiMode & UiMode.NightMask) == UiMode.NightYes;
    }

    /// <summary>
    /// Whether the user has disabled system animations (Settings > Developer options >
    /// Animator duration scale = Off, or an OS-level "remove animations" accessibility toggle
    /// that backs the same setting). Used to auto-default <c>ShimmerDrawable.ReduceMotion</c>.
    /// </summary>
    public static bool IsReducedMotionEnabled(Context context)
    {
        // Android 8+ exposes the effective animator state directly and avoids a settings-provider
        // read for every inflated widget.
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return !ValueAnimator.AreAnimatorsEnabled();
        }

        var resolver = context.ContentResolver;
        if (resolver == null) return false;

        try
        {
            return Settings.Global.GetFloat(resolver, Settings.Global.AnimatorDurationScale, 1f) == 0f;
        }
        catch (Java.Lang.SecurityException)
        {
            // This is a best-effort accessibility default. Some vendor builds restrict reads
            // of global settings; that must never make XML inflation fail.
            return false;
        }
    }

    /// <summary>
    /// Returns the display density factor for <paramref name="context"/> (1f if unavailable).
    /// </summary>
    public static float GetDensity(Context context)
        => context.Resources?.DisplayMetrics?.Density ?? 1f;

    /// <summary>
    /// Converts density-independent pixels to whole device pixels using a pre-fetched density.
    /// </summary>
    public static int DpFromDensity(float density, float value)
        => (int)MathF.Round(value * density);

    /// <summary>
    /// Converts density-independent pixels to whole device pixels for <paramref name="context"/>.
    /// </summary>
    public static int Dp(Context context, float value)
    {
        var metrics = context.Resources?.DisplayMetrics;
        return metrics == null
            ? (int)Math.Round(value)
            : (int)Math.Round(TypedValue.ApplyDimension(ComplexUnitType.Dip, value, metrics));
    }

    /// <summary>
    /// Muted foreground color for generated error content (icon and message).
    /// </summary>
    public static Color GetErrorContentColor(Context context)
        => IsDarkMode(context) ? DarkErrorContentColor : Color.Gray;

    /// <summary>
    /// Accent color for the generated retry button.
    /// </summary>
    public static Color GetAccentColor(Context context)
        => IsDarkMode(context) ? DarkAccentColor : LightAccentColor;

    /// <summary>
    /// Placeholder (skeleton shape) color used by <see cref="ShimmerPresets"/>.
    /// </summary>
    public static Color GetPlaceholderColor(Context context)
        => IsDarkMode(context) ? DarkPlaceholderColor : LightPlaceholderColor;

    /// <summary>
    /// Resolves a curated <see cref="ShimmerPalette"/> into concrete colors for light or dark mode.
    /// </summary>
    public static (Color Base, Color Highlight, Color Placeholder) GetPaletteColors(ShimmerPalette palette, bool isDark)
    {
        var (baseArgb, highlightArgb, placeholderArgb) = ShimmerMath.GetPaletteArgb(palette, isDark);
        return (new Color(baseArgb), new Color(highlightArgb), new Color(placeholderArgb));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int BaseAttr, int HighlightAttr)> Material3AttrCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Attempts to resolve Material 3 surface container theme attributes
    /// (<c>colorSurfaceContainer</c> and <c>colorSurfaceContainerHighest</c>) from the host theme
    /// without taking a compile-time dependency on Material Components.
    /// </summary>
    public static bool TryResolveMaterial3Colors(Context context, out Color baseColor, out Color highlightColor)
    {
        baseColor = default;
        highlightColor = default;

        var resources = context.Resources;
        var theme = context.Theme;
        var packageName = context.PackageName;
        if (resources == null || theme == null || string.IsNullOrEmpty(packageName))
            return false;

        var (baseAttr, highlightAttr) = Material3AttrCache.GetOrAdd(packageName, static (pkg, res) => (
            res.GetIdentifier("colorSurfaceContainer", "attr", pkg),
            res.GetIdentifier("colorSurfaceContainerHighest", "attr", pkg)
        ), resources);
        if (baseAttr == 0 || highlightAttr == 0)
            return false;

        using var tvBase = new TypedValue();
        using var tvHighlight = new TypedValue();
        if (!theme.ResolveAttribute(baseAttr, tvBase, true) || !theme.ResolveAttribute(highlightAttr, tvHighlight, true))
            return false;

        if (!TryReadTypedColor(resources, theme, tvBase, out baseColor))
            return false;
        if (!TryReadTypedColor(resources, theme, tvHighlight, out highlightColor))
            return false;

        return true;
    }

    private static bool TryReadTypedColor(Resources resources, Resources.Theme theme, TypedValue tv, out Color color)
    {
        if (tv.Type >= DataType.FirstColorInt && tv.Type <= DataType.LastColorInt)
        {
            color = new Color(tv.Data);
            return true;
        }
        if (tv.ResourceId != 0)
        {
            color = new Color(resources.GetColor(tv.ResourceId, theme));
            return true;
        }
        color = default;
        return false;
    }

    /// <summary>
    /// A rounded-rectangle placeholder bar in the theme-aware placeholder color.
    /// </summary>
    public static Android.Graphics.Drawables.GradientDrawable CreateRoundedPlaceholder(Context context, float cornerRadiusDp)
        => CreateRoundedPlaceholder(GetPlaceholderColor(context), Dp(context, cornerRadiusDp));

    /// <summary>
    /// A rounded-rectangle placeholder bar with an explicit color and corner radius in pixels.
    /// </summary>
    public static Android.Graphics.Drawables.GradientDrawable CreateRoundedPlaceholder(Color color, float cornerRadiusPx)
    {
        var drawable = new Android.Graphics.Drawables.GradientDrawable();
        drawable.SetShape(Android.Graphics.Drawables.ShapeType.Rectangle);
        drawable.SetColor(color);
        if (cornerRadiusPx > 0f)
        {
            drawable.SetCornerRadius(cornerRadiusPx);
        }
        return drawable;
    }

    /// <summary>
    /// Default base/highlight gradient colors for <see cref="Shimmer.NET.Widgets.ShimmerFrameLayout"/> when
    /// not explicitly overridden via XML or code. Shifts to a deep-graphite sweep in dark mode
    /// so shimmers created without any color configuration look correct out of the box.
    /// </summary>
    public static (Color Base, Color Highlight) GetDefaultShimmerColors(Context context)
        => IsDarkMode(context)
            ? (DarkBaseColor, DarkHighlightColor)
            : (Color.LightGray, Color.White);
}
