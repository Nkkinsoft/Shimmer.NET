using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Provider;
using Android.Util;

namespace Shimmer.NET.Helpers;

/// <summary>
/// Shared dark-mode detection and theme-aware color defaults used by
/// <see cref="ShimmerPresets"/> and <see cref="Shimmer.NET.Widgets.ShimmerFrameLayout"/>.
/// </summary>
internal static class ShimmerTheme
{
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
        => IsDarkMode(context) ? Color.ParseColor("#B0B0B0") : Color.Gray;

    /// <summary>
    /// Accent color for the generated retry button.
    /// </summary>
    public static Color GetAccentColor(Context context)
        => IsDarkMode(context) ? Color.ParseColor("#64B5F6") : Color.ParseColor("#2196F3");

    /// <summary>
    /// Placeholder (skeleton shape) color used by <see cref="ShimmerPresets"/>.
    /// </summary>
    public static Color GetPlaceholderColor(Context context)
        => IsDarkMode(context) ? Color.ParseColor("#424242") : Color.ParseColor("#E0E0E0");

    /// <summary>
    /// A rounded-rectangle placeholder bar in the theme-aware placeholder color.
    /// </summary>
    public static Android.Graphics.Drawables.GradientDrawable CreateRoundedPlaceholder(Context context, float cornerRadiusDp)
    {
        var drawable = new Android.Graphics.Drawables.GradientDrawable();
        drawable.SetShape(Android.Graphics.Drawables.ShapeType.Rectangle);
        drawable.SetColor(GetPlaceholderColor(context));
        drawable.SetCornerRadius(Dp(context, cornerRadiusDp));
        return drawable;
    }

    /// <summary>
    /// Default base/highlight gradient colors for <see cref="Shimmer.NET.Widgets.ShimmerFrameLayout"/> when
    /// not explicitly overridden via XML or code. Shifts to a deep-graphite sweep in dark mode
    /// so shimmers created without any color configuration look correct out of the box.
    /// </summary>
    public static (Color Base, Color Highlight) GetDefaultShimmerColors(Context context)
        => IsDarkMode(context)
            ? (Color.ParseColor("#3A3A3A"), Color.ParseColor("#4F4F4F"))
            : (Color.LightGray, Color.White);
}
