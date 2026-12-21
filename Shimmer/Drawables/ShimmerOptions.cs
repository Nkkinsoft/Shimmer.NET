namespace Shimmer.NET.Drawables;

/// <summary>
/// Controls the visual animation style rendered by <see cref="ShimmerDrawable"/>.
/// </summary>
public enum ShimmerStyle
{
    /// <summary>Classic directional gradient sweep across the bounds.</summary>
    Sweep = 0,
    /// <summary>Static breathing alpha pulse without moving the gradient (same visual as reduced motion).</summary>
    Pulse = 1,
    /// <summary>Smooth sinusoidal breathing wave that modulates alpha continuously.</summary>
    Wave = 2
}

/// <summary>
/// Curated, theme-aware color palettes for shimmer gradients and skeleton placeholders.
/// </summary>
public enum ShimmerPalette
{
    /// <summary>Balanced neutral gray palette suitable for most surfaces.</summary>
    Neutral = 0,
    /// <summary>Subtle warm-stone tint for editorial or lifestyle surfaces.</summary>
    Warm = 1,
    /// <summary>Subtle cool-slate tint for productivity or financial surfaces.</summary>
    Cool = 2,
    /// <summary>Higher-contrast palette for improved skeleton legibility.</summary>
    HighContrast = 3
}
