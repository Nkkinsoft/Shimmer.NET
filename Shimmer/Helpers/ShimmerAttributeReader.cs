using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Shimmer.NET.Drawables;

namespace Shimmer.NET.Helpers;

/// <summary>
/// Fully resolved <c>app:shimmer_*</c> attribute values, ready to hand to
/// <see cref="ShimmerDrawable.ApplyInitialAttributes"/>. Colors already have the theme-aware
/// default and any alpha override applied, and <see cref="ReduceMotion"/> already accounts for
/// the system animator-duration-scale setting when not explicitly overridden in XML.
/// </summary>
internal readonly record struct ShimmerAttributeSet(
    Color BaseColor,
    Color HighlightColor,
    float Angle,
    long Duration,
    long RepeatDelay,
    int RepeatCount,
    ValueAnimatorRepeatMode RepeatMode,
    float Intensity,
    float Dropoff,
    ShimmerDirection? Direction,
    ShimmerShape? Shape,
    ShimmerStyle? Style,
    bool UseMask,
    bool MaskUsesBaseColor,
    bool AutoSkeleton,
    bool IsLoading,
    bool AutoStart,
    bool ReduceMotion);

/// <summary>
/// Parses the <c>ShimmerFrameLayout</c> declare-styleable (shared by every shimmer widget, since
/// Android styleable attribute IDs aren't tied to a specific view type) into a
/// <see cref="ShimmerAttributeSet"/>. Centralizing this here means a newly-declared
/// <c>shimmer_*</c> attribute only needs wiring up once for every widget to pick it up, instead
/// of once per widget - the exact "declared but inert" bug class this library has shipped before.
/// </summary>
internal static class ShimmerAttributeReader
{
    public static ShimmerAttributeSet Read(Context context, IAttributeSet? attrs, int defStyleAttr = 0)
    {
        Color? baseColor = null;
        Color? highlightColor = null;
        float angle = 20f;
        long duration = 1000;
        long repeatDelay = 0;
        int repeatCount = -1;
        var repeatMode = ValueAnimatorRepeatMode.Restart;
        float intensity = 0.3f;
        float dropoff = 0.5f;
        ShimmerDirection? direction = null;
        ShimmerShape? shape = null;
        ShimmerStyle? style = null;
        bool useMask = false;
        bool maskUsesBaseColor = false;
        bool autoSkeleton = false;
        bool isLoading = false;
        bool autoStart = true;
        int? baseAlpha = null;
        int? highlightAlpha = null;
        bool? reduceMotionOverride = null;

        if (attrs != null || defStyleAttr != 0)
        {
            var a = context.ObtainStyledAttributes(attrs, Resource.Styleable.ShimmerFrameLayout, defStyleAttr, 0);
            try
            {
                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_base_color))
                    baseColor = a.GetColor(Resource.Styleable.ShimmerFrameLayout_shimmer_base_color, Color.LightGray);

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_highlight_color))
                    highlightColor = a.GetColor(Resource.Styleable.ShimmerFrameLayout_shimmer_highlight_color, Color.White);

                angle = a.GetFloat(Resource.Styleable.ShimmerFrameLayout_shimmer_angle, angle);
                duration = a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_duration, (int)duration);
                repeatCount = a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_repeat_count, repeatCount);
                intensity = a.GetFloat(Resource.Styleable.ShimmerFrameLayout_shimmer_intensity, intensity);
                dropoff = a.GetFloat(Resource.Styleable.ShimmerFrameLayout_shimmer_dropoff, dropoff);
                isLoading = a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_is_loading, isLoading);

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_direction))
                {
                    direction = (ShimmerDirection)a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_direction, (int)ShimmerDirection.LeftToRight);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_shape))
                {
                    shape = (ShimmerShape)a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_shape, (int)ShimmerShape.Linear);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_style))
                {
                    style = (ShimmerStyle)a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_style, (int)ShimmerStyle.Sweep);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_repeat_mode))
                {
                    repeatMode = (ValueAnimatorRepeatMode)a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_repeat_mode, (int)ValueAnimatorRepeatMode.Restart);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_repeat_delay))
                {
                    repeatDelay = a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_repeat_delay, 0);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_use_mask))
                {
                    useMask = a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_use_mask, false);
                }

                maskUsesBaseColor = a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_mask_uses_base_color, maskUsesBaseColor);
                autoSkeleton = a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_auto_skeleton, autoSkeleton);

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_auto_start))
                {
                    autoStart = a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_auto_start, true);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_base_alpha))
                {
                    baseAlpha = Math.Clamp(a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_base_alpha, 255), 0, 255);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_highlight_alpha))
                {
                    highlightAlpha = Math.Clamp(a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_highlight_alpha, 255), 0, 255);
                }

                if (a.HasValue(Resource.Styleable.ShimmerFrameLayout_shimmer_reduce_motion))
                {
                    reduceMotionOverride = a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_reduce_motion, false);
                }
            }
            finally
            {
                a.Recycle();
                a.Dispose();
            }
        }

        // Fall back to theme-aware defaults (light gray/white in light mode, deep graphite in
        // dark mode) for any color not explicitly set via XML.
        if (baseColor == null || highlightColor == null)
        {
            var (defaultBase, defaultHighlight) = ShimmerTheme.GetDefaultShimmerColors(context);
            baseColor ??= defaultBase;
            highlightColor ??= defaultHighlight;
        }

        // Apply explicit alpha overrides last, after both XML colors and theme-aware defaults
        // have been resolved, so shimmer_base_alpha/shimmer_highlight_alpha work regardless of
        // where the color itself came from.
        if (baseAlpha.HasValue)
        {
            var c = baseColor.Value;
            baseColor = new Color(c.R, c.G, c.B, baseAlpha.Value);
        }

        if (highlightAlpha.HasValue)
        {
            var c = highlightColor.Value;
            highlightColor = new Color(c.R, c.G, c.B, highlightAlpha.Value);
        }

        bool reduceMotion = reduceMotionOverride ?? ShimmerTheme.IsReducedMotionEnabled(context);

        return new ShimmerAttributeSet(
            baseColor.Value, highlightColor.Value,
            angle, duration, repeatDelay, repeatCount, repeatMode,
            intensity, dropoff,
            direction, shape, style,
            useMask, maskUsesBaseColor, autoSkeleton, isLoading, autoStart, reduceMotion);
    }

    /// <summary>
    /// Reads the <see cref="Shimmer.NET.Widgets.ShimmerGroup"/> clock settings from the same
    /// styleable: <c>shimmer_duration</c>, <c>shimmer_repeat_delay</c>,
    /// <c>shimmer_stagger_delay</c> and <c>shimmer_use_shared_shader</c>.
    /// </summary>
    public static ShimmerGroupAttributeSet ReadGroup(Context context, IAttributeSet? attrs, int defStyleAttr = 0)
    {
        var defaults = new ShimmerGroupAttributeSet(1000, 0, 0, false);
        if (attrs == null && defStyleAttr == 0) return defaults;

        var a = context.ObtainStyledAttributes(attrs, Resource.Styleable.ShimmerFrameLayout, defStyleAttr, 0);
        try
        {
            return new ShimmerGroupAttributeSet(
                a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_duration, (int)defaults.Duration),
                a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_repeat_delay, (int)defaults.RepeatDelay),
                a.GetInt(Resource.Styleable.ShimmerFrameLayout_shimmer_stagger_delay, (int)defaults.StaggerDelay),
                a.GetBoolean(Resource.Styleable.ShimmerFrameLayout_shimmer_use_shared_shader, defaults.UseSharedShader));
        }
        finally
        {
            a.Recycle();
            a.Dispose();
        }
    }
}

/// <summary>
/// <c>app:shimmer_*</c> values that configure a <see cref="Shimmer.NET.Widgets.ShimmerGroup"/>'s shared clock.
/// </summary>
internal readonly record struct ShimmerGroupAttributeSet(long Duration, long RepeatDelay, long StaggerDelay, bool UseSharedShader);
