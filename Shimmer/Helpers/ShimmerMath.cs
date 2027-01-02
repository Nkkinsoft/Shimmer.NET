using Shimmer.NET.Drawables;

namespace Shimmer.NET.Helpers;

/// <summary>
/// Pure-C# shimmer timing, geometry, and palette math shared by Android widgets and host tests.
/// </summary>
internal static class ShimmerMath
{
    // Hidden/paused hosts and Content/Error widgets never need clock ticks.
    internal static bool IsClockParticipant(bool isLoading, bool hostVisible, bool isDisposed)
        => isLoading && hostVisible && !isDisposed;

    // The drawable renders a constant delay frame (transparent overlay or the mask's base).
    // Entering/leaving the delay must redraw once, but repeated ticks inside it are identical.
    internal static bool ProgressChangesPixels(float previous, float next)
        => previous != next && !(previous > 1f && next > 1f);

    // Multiplies a color's intrinsic alpha with the drawable's external alpha (0..255).
    internal static int CompositeAlpha(int baseAlpha, int externalAlpha)
        => ClampAlpha((ClampAlpha(baseAlpha) * ClampAlpha(externalAlpha) + 127) / 255);

    // Reuses a group-applied shader local matrix only when the drawable is still using that
    // shared shader at origin (0,0) and drawing the exact progress that matrix was built for.
    internal static bool ShouldReuseSharedMatrix(
        bool usingSharedShader,
        bool sharedMatrixApplied,
        bool hasZeroOrigin,
        float rawOffset,
        float sharedMatrixProgress)
        => usingSharedShader && sharedMatrixApplied && hasZeroOrigin && rawOffset == sharedMatrixProgress;

    internal static float ClampLastLineWidthFraction(float fraction)
        => float.IsFinite(fraction) ? Math.Clamp(fraction, 0.1f, 1f) : 0.6f;

    // Only infinite internal animations with a real constant delay may reuse delay frames.
    // Finite animations retain their existing final callback behavior.
    internal static bool CanReuseStandaloneDelay(long repeatDelay, int repeatCount, bool externallyDriven, bool ownAnimator)
        => repeatDelay > 0 && repeatCount == -1 && !externallyDriven && ownAnimator;

    internal static float StaggeredProgress(float progress, int index, float stagger, float range)
    {
        if (!float.IsFinite(progress) || !float.IsFinite(stagger) || !float.IsFinite(range) || range <= 0f)
            return 0f;

        if (index <= 0 || stagger <= 0f)
        {
            float wrapped = progress % range;
            return wrapped < 0f ? wrapped + range : wrapped;
        }

        float shifted = (progress - index * stagger) % range;
        return shifted < 0f ? shifted + range : shifted;
    }

    internal static (float Start, float Center, float End) GradientStops(float intensity, float dropoff)
    {
        float clampedIntensity = ClampUnit(intensity, 0.3f);
        float clampedDropoff = float.IsFinite(dropoff) ? Math.Clamp(dropoff, 0.01f, 1f) : 0.5f;
        float start = Math.Max((1f - clampedIntensity - clampedDropoff) / 2f, 0f);
        float center = 0.5f;
        float end = Math.Min((1f + clampedIntensity + clampedDropoff) / 2f, 1f);
        return (start, center, end);
    }

    internal static float ClampUnit(float value, float fallback)
        => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : fallback;

    internal static int ClampAlpha(int alpha)
        => Math.Clamp(alpha, 0, 255);

    internal static long NormalizeDuration(long duration)
        => Math.Max(1L, duration);

    internal static long NormalizeRepeatDelay(long repeatDelay)
        => Math.Max(0L, repeatDelay);

    internal static int NormalizeRepeatCount(int repeatCount)
        => Math.Max(-1, repeatCount);

    internal static float NormalizeAngle(float angle, float fallback = 20f)
        => float.IsFinite(angle) ? angle : fallback;

    internal static float ComputeAnimatedRange(long duration, long repeatDelay)
    {
        long d = NormalizeDuration(duration);
        long r = NormalizeRepeatDelay(repeatDelay);
        return 1f + (float)r / d;
    }

    /// <summary>
    /// Maps a 0..1 animator fraction onto the shimmer's 0..animatedRange progress space.
    /// In Reverse mode with a non-zero repeat delay, Android reverses the raw fraction from
    /// 1 down to 0, which would place the delay at the start of the reverse pass instead of
    /// at the end. When <paramref name="isReversedIteration"/> is true, we play the sweep in
    /// reverse during the active window [0..1] and keep the pause at the tail (> 1).
    /// </summary>
    internal static float ComputeEffectiveProgress(
        float animatedFraction,
        float animatedRange,
        bool isReverseMode,
        bool isReversedIteration)
    {
        if (!float.IsFinite(animatedFraction) || !float.IsFinite(animatedRange) || animatedRange <= 0f)
            return 0f;

        if (!isReverseMode || animatedRange <= 1f)
            return animatedFraction * animatedRange;

        // On reversed iterations Android drives animatedFraction from 1 -> 0; re-normalize
        // elapsed time along the cycle to [0..animatedRange] so the delay always sits at the end.
        float elapsed = (isReversedIteration ? 1f - animatedFraction : animatedFraction) * animatedRange;
        if (elapsed > 1f)
            return elapsed;

        return isReversedIteration ? 1f - elapsed : elapsed;
    }

    /// <summary>
    /// Computes the alpha (0..255) for the static Pulse style (and reduced-motion mode).
    /// Clamps the triangle wave so overshooting interpolators never produce negative alpha.
    /// </summary>
    internal static int ComputePulseAlpha(float rawOffset, int externalAlpha)
    {
        int clampedAlpha = ClampAlpha(externalAlpha);
        float offset = float.IsFinite(rawOffset) ? Math.Clamp(rawOffset, 0f, 1f) : 0f;
        float wave = Math.Clamp(1f - Math.Abs(offset * 2f - 1f), 0f, 1f);
        return ClampAlpha((int)MathF.Round(clampedAlpha * (0.35f + 0.65f * wave)));
    }

    /// <summary>
    /// Computes the alpha (0..255) for the smooth sinusoidal Wave style.
    /// </summary>
    internal static int ComputeWaveAlpha(float rawOffset, int externalAlpha)
    {
        int clampedAlpha = ClampAlpha(externalAlpha);
        float offset = float.IsFinite(rawOffset) ? Math.Clamp(rawOffset, 0f, 1f) : 0f;
        float wave = 0.5f - 0.5f * MathF.Cos(offset * MathF.Tau);
        return ClampAlpha((int)MathF.Round(clampedAlpha * (0.30f + 0.70f * wave)));
    }

    /// <summary>
    /// Resolves layout-relative directions (4 = StartToEnd, 5 = EndToStart) against RTL state.
    /// </summary>
    internal static int ResolveDirection(int direction, bool isRtl) => direction switch
    {
        4 => isRtl ? 1 : 0, // StartToEnd -> RTL ? RightToLeft : LeftToRight
        5 => isRtl ? 0 : 1, // EndToStart -> RTL ? LeftToRight : RightToLeft
        >= 0 and <= 3 => direction,
        _ => 0
    };

    /// <summary>
    /// Computes the gradient translation offset (dx, dy) for a sweep at <paramref name="rawOffset"/>.
    /// </summary>
    internal static (float Dx, float Dy) ComputeSweepOffset(float rawOffset, float width, float height, int resolvedDirection)
    {
        if (!float.IsFinite(rawOffset) || !float.IsFinite(width) || !float.IsFinite(height))
            return (0f, 0f);

        return resolvedDirection switch
        {
            0 => (width * (rawOffset * 2f - 1f), 0f),  // LeftToRight
            1 => (width * (1f - rawOffset * 2f), 0f),  // RightToLeft
            2 => (0f, height * (rawOffset * 2f - 1f)), // TopToBottom
            3 => (0f, height * (1f - rawOffset * 2f)), // BottomToTop
            _ => (width * (rawOffset * 2f - 1f), 0f)
        };
    }

    /// <summary>
    /// Deterministic pseudo-random last-line width fraction in [0.40, 0.85] for skeleton paragraphs.
    /// Uses a SplitMix32 finalizer so adjacent seeds/indices produce visibly varied widths without
    /// non-deterministic randomness across runs or screenshot tests.
    /// </summary>
    internal static float ComputeSeededLastLineFraction(int seed, int index = 0)
    {
        unchecked
        {
            uint z = (uint)seed + (uint)index * 0x9E3779B9u + 0x9E3779B9u;
            z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
            z = (z ^ (z >> 13)) * 0xC2B2AE35u;
            z ^= z >> 16;
            float unit = (z & 0x00FFFFFFu) / 16777215f;
            return 0.40f + unit * 0.45f;
        }
    }

    /// <summary>
    /// Returns packed ARGB values for a curated <see cref="ShimmerPalette"/> in light or dark mode.
    /// </summary>
    internal static (int BaseArgb, int HighlightArgb, int PlaceholderArgb) GetPaletteArgb(ShimmerPalette palette, bool isDark)
    {
        return (palette, isDark) switch
        {
            (ShimmerPalette.Warm, false) => (unchecked((int)0xFFE6DFD5), unchecked((int)0xFFF7F2EA), unchecked((int)0xFFEAE3D9)),
            (ShimmerPalette.Warm, true) => (unchecked((int)0xFF3F3A34), unchecked((int)0xFF575047), unchecked((int)0xFF47413B)),
            (ShimmerPalette.Cool, false) => (unchecked((int)0xFFDCE3EC), unchecked((int)0xFFF2F6FB), unchecked((int)0xFFE1E8F0)),
            (ShimmerPalette.Cool, true) => (unchecked((int)0xFF333B46), unchecked((int)0xFF495464), unchecked((int)0xFF3B4451)),
            (ShimmerPalette.HighContrast, false) => (unchecked((int)0xFFBDBDBD), unchecked((int)0xFFFFFFFF), unchecked((int)0xFFC8C8C8)),
            (ShimmerPalette.HighContrast, true) => (unchecked((int)0xFF2B2B2B), unchecked((int)0xFF666666), unchecked((int)0xFF363636)),
            (_, false) => (unchecked((int)0xFFCCCCCC), unchecked((int)0xFFFFFFFF), unchecked((int)0xFFE0E0E0)),
            (_, true) => (unchecked((int)0xFF3A3A3A), unchecked((int)0xFF4F4F4F), unchecked((int)0xFF424242))
        };
    }
}

