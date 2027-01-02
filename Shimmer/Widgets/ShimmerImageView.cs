using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Util;
using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;

namespace Shimmer.NET.Widgets;

/// <summary>
/// An <see cref="ImageView"/> that owns its own <see cref="ShimmerDrawable"/>, so a single view
/// can shimmer without wrapping it in a <see cref="ShimmerFrameLayout"/>. Supports the same
/// <c>app:shimmer_*</c> XML attributes as <see cref="ShimmerFrameLayout"/>.
/// Mask mode (<c>shimmer_use_mask</c>) only shows anything over pixels this view already
/// renders - an ImageView with no image and no background has nothing to mask onto, so pair it
/// with a placeholder background/image or leave masking off (the default) to use the plain
/// overlay sweep instead.
/// </summary>
[Register("shimmer.net.widgets.ShimmerImageView")]
public class ShimmerImageView : ImageView, IShimmerHost
{
    private readonly ShimmerDrawable _shimmerDrawable = new();
    private bool _userPaused;
    private bool _disposed;

    /// <summary>
    /// Gets the underlying ShimmerDrawable.
    /// </summary>
    public ShimmerDrawable ShimmerDrawable => _shimmerDrawable;

    int IShimmerHost.HostWidth => Width;
    int IShimmerHost.HostHeight => Height;
    bool IShimmerHost.IsHostDisposed => _disposed;

    /// <summary>
    /// Gets or sets whether the shimmer is currently sweeping over this view.
    /// </summary>
    public bool IsLoading
    {
        get => _shimmerDrawable.IsLoading;
        set => _shimmerDrawable.IsLoading = value;
    }

    public ShimmerImageView(Context context) : base(context)
    {
        Init(null, 0);
    }

    public ShimmerImageView(Context context, IAttributeSet attrs) : base(context, attrs)
    {
        Init(attrs, 0);
    }

    public ShimmerImageView(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
    {
        Init(attrs, defStyleAttr);
    }

    // Required so the .NET-for-Android runtime can activate a managed peer for an existing
    // Java-side instance (e.g. XML layout inflation calls the Java constructor directly, which
    // then needs to marshal back to this managed type via this constructor). Without it,
    // inflation fails with "Could not activate JNI Handle ... as managed type".
    protected ShimmerImageView(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }


    // Base-draw callback cached once instead of allocating a closure on every frame.
    private Action<Canvas>? _drawBase;

    // Drives the animator from this view's *effective* visibility. OnVisibilityChanged reports
    // the visibility of whichever ancestor changed, not of this view, and attach/focus events
    // used to start the sweep unconditionally - so a placeholder hidden with Gone (but left in
    // the Loading state, as apps commonly do) kept a 60fps animator alive for nothing.
    private void SyncHostVisible()
    {
        if (_disposed) return;
        _shimmerDrawable.HostVisible = !_userPaused && IsAttachedToWindow && IsShown && _windowFocused;
    }

    /// <summary>
    /// Temporarily stops the shimmer sweep without changing <see cref="IsLoading"/>.
    /// Call from Activity/Fragment lifecycle callbacks (e.g. <c>OnPause</c>).
    /// </summary>
    public void Pause()
    {
        _userPaused = true;
        SyncHostVisible();
    }

    /// <summary>
    /// Resumes a sweep previously stopped by <see cref="Pause"/>, if still loading.
    /// </summary>
    public void Resume()
    {
        _userPaused = false;
        SyncHostVisible();
    }

    /// <summary>
    /// Applies a curated <see cref="ShimmerPalette"/> adapted to the current light or dark theme.
    /// </summary>
    public void ApplyPalette(ShimmerPalette palette)
    {
        var context = Context;
        if (context == null || _disposed) return;
        _shimmerDrawable.ApplyPalette(palette, ShimmerTheme.IsDarkMode(context));
    }

    /// <summary>
    /// Applies Material 3 surface container colors (<c>colorSurfaceContainer</c> /
    /// <c>colorSurfaceContainerHighest</c>) from the host theme if available.
    /// Returns <see langword="true"/> when Material 3 tokens were resolved and applied.
    /// </summary>
    public bool ApplyMaterial3Colors()
    {
        var context = Context;
        if (context == null || _disposed) return false;
        if (!ShimmerTheme.TryResolveMaterial3Colors(context, out var baseColor, out var highlightColor))
            return false;

        _shimmerDrawable.SetColors(baseColor, highlightColor);
        return true;
    }

    // Last focus state reported to OnWindowFocusChanged (seeded on attach).
    private bool _windowFocused;

    private void Init(IAttributeSet? attrs, int defStyleAttr)
    {
        _shimmerDrawable.SetCallback(this);
        // Not attached yet: keep XML is_loading/auto_start from starting an animator until shown.
        _shimmerDrawable.HostVisible = false;

        var cfg = ShimmerAttributeReader.Read(Context!, attrs, defStyleAttr);

        _shimmerDrawable.ApplyInitialAttributes(
            cfg.BaseColor, cfg.HighlightColor,
            cfg.Angle, cfg.Duration, cfg.RepeatDelay, cfg.RepeatCount, cfg.RepeatMode,
            cfg.Intensity, cfg.Dropoff,
            cfg.Direction, cfg.Shape, cfg.Style,
            cfg.UseMask, cfg.MaskUsesBaseColor, cfg.IsLoading, cfg.AutoStart, cfg.ReduceMotion);
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (!_disposed) _shimmerDrawable.SetBounds(0, 0, w, h);
    }

    // Cached from OnScrollChanged so Draw() doesn't read ScrollX/ScrollY over JNI every frame.
    private int _scrollX;
    private int _scrollY;

    protected override void OnScrollChanged(int l, int t, int oldl, int oldt)
    {
        base.OnScrollChanged(l, t, oldl, oldt);
        _scrollX = l;
        _scrollY = t;
    }

    // Feeds the resolved layout direction to the drawable so StartToEnd/EndToStart follow RTL.
    public override void OnRtlPropertiesChanged(Android.Views.LayoutDirection layoutDirection)
    {
        base.OnRtlPropertiesChanged(layoutDirection);
        if (!_disposed) _shimmerDrawable.SetLayoutDirection(layoutDirection);
    }

    protected override bool VerifyDrawable(Drawable who)
    {
        return who == _shimmerDrawable || base.VerifyDrawable(who);
    }

    public override void Draw(Canvas? canvas)
    {
        if (canvas == null) return;
        if (_disposed)
        {
            base.Draw(canvas);
            return;
        }
        ShimmerCompositing.Draw(this, canvas, _shimmerDrawable, _drawBase ??= c => base.Draw(c), _scrollX, _scrollY);
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        _windowFocused = HasWindowFocus;
        SyncHostVisible();
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        if (!_disposed) _shimmerDrawable.HostVisible = false;
    }

    protected override void OnVisibilityChanged(Android.Views.View changedView, Android.Views.ViewStates visibility)
    {
        base.OnVisibilityChanged(changedView, visibility);
        SyncHostVisible();
    }

    public override void OnWindowFocusChanged(bool hasWindowFocus)
    {
        base.OnWindowFocusChanged(hasWindowFocus);
        _windowFocused = hasWindowFocus;
        SyncHostVisible();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _shimmerDrawable.SetCallback(null);
            _shimmerDrawable.Dispose();
        }
        base.Dispose(disposing);
    }
}
