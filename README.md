# Shimmer.NET

A high-performance, pure C# shimmer/skeleton-loading library for .NET Android. No Java/Kotlin bindings — the gradient engine, view widgets, and state machine are all native C#.

- **Content-aware masking** — `PorterDuff.Mode.SrcIn` shimmer that hugs text and view bounds instead of painting over transparent background.
- **Synchronized sweeping** — `ShimmerGroup` drives many independent shimmers off one clock for a perfectly unified sweep.
- **Built-in state machine** — `Loading` / `Content` / `Error` transitions with cross-fade, plus a generated retry view.
- **Theme-aware by default** — colors adapt to light/dark mode out of the box, no configuration required.
- **Single-view widgets** — `ShimmerTextView` / `ShimmerImageView` shimmer on their own, no wrapping container required.
- **Reduced-motion aware** — automatically falls back to a static alpha pulse when the user has disabled system animations.

## Contents

- [Installation](#installation)
- [Core components](#core-components)
- [XML attributes](#xml-attributes)
- [Runtime API reference](#runtime-api-reference)
- [Lifecycle & performance](#lifecycle--performance)
- [Masking mode](#masking-mode)
- [Examples](#examples)
- [Troubleshooting](#troubleshooting)
- [Contributing](#contributing)

## Installation

```xml
<PackageReference Include="Shimmer.NET" Version="2.1.0" />
```

Targets `net10.0-android` and `net11.0-android` (minimum Android 7.0, API 24). Requires the .NET Android workload. Use 2.0.1 or later: 2.0.0 required apps to enable preview features.

## Core components

### `ShimmerDrawable`

The core engine: a `Drawable` that builds a `LinearGradient`/`RadialGradient` shader (base → highlight → base) and repositions it every animation tick. Exposes every visual/timing knob (`Style`, `Direction`, `Shape`, `Intensity`, `Dropoff`, `Angle`, `Duration`, `RepeatDelay`, `RepeatCount`, `RepeatMode`, `Interpolator`, `AutoStart`, `ReduceMotion`, `ApplyPalette(...)`) so you can drive it manually if you're not using `ShimmerFrameLayout`.

### `ShimmerFrameLayout`

A `FrameLayout` (XML tag `shimmer.net.widgets.ShimmerFrameLayout`) that owns a `ShimmerDrawable` and applies it over its children. Supports:

- **Overlay mode** (default): draws the shimmer on top of your placeholder views.
- **Mask mode** (`app:shimmer_use_mask="true"`): the shimmer only paints where child content already has non-transparent pixels — see [Masking mode](#masking-mode).
- A `ShimmerState` (`Loading` / `Content` / `Error`) state machine via `State` / `SetState(...)`, with automatic alpha cross-fading.
- `ShowError(message, retryText, onRetry)` (and an overload accepting a custom `iconResId`) to generate and show a retry view without building your own layout.
- `AutoSkeleton()` / `AutoSkeleton(ShimmerSkeletonOptions)` to turn your real content into a skeleton while loading: every descendant `TextView`/`ImageView` gets a rounded placeholder (with optional multi-line text bars, circular square images, custom colors/radii, and per-view opt-out via `SetAutoSkeletonSkip`), restored automatically when loading ends. Nested Shimmer widgets and `RecyclerView`s are skipped.
- `ApplyPalette(ShimmerPalette)` and opt-in `ApplyMaterial3Colors()` for theme-aware color schemes.

### `ShimmerGroup`

A `LinearLayout` that runs a single shared `ValueAnimator` and pushes its progress into every descendant `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView`, so a profile header, a card, labels, and a list can all sweep in lockstep. Children are re-scanned only when the view hierarchy or layout changes, and nested `ShimmerGroup`s remain independent. The clock runs only while the group is attached, its window has focus, and at least one child is loading. Set `StaggerDelay` (ms) for a cascading sweep where each child runs that much behind the previous one. Set `UseSharedShader = true` to build one gradient for children of identical size and appearance instead of one per child (`IsClockRunning` and `ShimmerDrawable.IsUsingSharedShader` expose the state).

### `ShimmerTextView` / `ShimmerImageView`

`TextView` (XML tag `shimmer.net.widgets.ShimmerTextView`) and `ImageView` (`shimmer.net.widgets.ShimmerImageView`) subclasses that each own their own `ShimmerDrawable` directly — no wrapping `ShimmerFrameLayout` needed for a single label or thumbnail. Same `app:shimmer_*` attributes, same overlay/mask draw modes, `IsLoading`, `Pause()`/`Resume()`, and `ApplyPalette(...)`. Mask mode only shows anything over pixels the view already renders, so an empty `TextView` or an `ImageView` with no image/background has nothing to mask onto — give it real content/background first, or leave `shimmer_use_mask` off (the default) to use the overlay sweep instead.

### `ShimmerRecyclerView`

A `RecyclerView` wrapper with a single lifecycle-gated synchronized clock driving every visible placeholder row in lockstep. Use `ShowLoading(layoutId, count)` for XML row layouts or `ShowLoading(ctx => ShimmerPresets.CreateMediaRow(ctx), count)` for code-built presets; `HideLoading()` restores whatever adapter was set beforehand.

### `ShimmerPresets`

Static factories that build a ready-to-add `ShimmerFrameLayout` (or `ShimmerGroup`) entirely in code — no XML needed:

- `ShimmerPresets.CreateProfile(context, cornerRadius = 8f)` — circular avatar + two rounded text lines.
- `ShimmerPresets.CreatePost(context, cornerRadius = 8f)` — rounded image block + rounded text lines.
- `ShimmerPresets.CreateList(context, itemCount = 5, cornerRadius = 8f)` — `itemCount` synchronized post rows inside a `ShimmerGroup`.
- `ShimmerPresets.CreateComment(context, lineCount = 2, cornerRadius = 8f)` (+ seeded overload) — small circular avatar, author line, and body lines whose last line is shorter.
- `ShimmerPresets.CreateGrid(context, columns = 2, rows = 3, tileHeightDp = 120f, cornerRadius = 8f)` — gallery/product tiles (image block + caption) swept by a single shimmer.
- `ShimmerPresets.CreateMediaRow` / `CreateMediaList` (+ seeded overloads) — RTL-aware horizontal media/news rows and synchronized feeds.
- `ShimmerPresets.CreateChips` — horizontal row of rounded chip placeholders.

All of them use density-independent dimensions (`cornerRadius` is in dp) and pick their placeholder color from `ShimmerTheme` (via `GradientDrawable`, not a flat rectangle), so they scale across screens, adapt to dark mode automatically, and read as rounded skeletons rather than hard-edged blocks.

## XML attributes

All attributes are declared once and shared by every widget that owns a `ShimmerDrawable` — `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView` — under the `app:` namespace.

| Attribute | Type | Notes |
|---|---|---|
| `shimmer_base_color` | color | Defaults to a theme-aware light gray / deep graphite if omitted. |
| `shimmer_highlight_color` | color | Defaults to a theme-aware highlight if omitted. |
| `shimmer_base_alpha` | integer (0–255) | Overrides the base color's alpha channel. |
| `shimmer_highlight_alpha` | integer (0–255) | Overrides the highlight color's alpha channel. |
| `shimmer_angle` | float | Tilt of a `Linear` gradient, in degrees. |
| `shimmer_duration` | integer (ms) | Sweep duration. Default `1000`. |
| `shimmer_repeat_count` | integer | `-1` for infinite (default). |
| `shimmer_repeat_mode` | enum: `restart`, `reverse` | |
| `shimmer_repeat_delay` | integer (ms) | Pause between sweeps. |
| `shimmer_intensity` | float (0–1) | Width of the highlight band. |
| `shimmer_dropoff` | float (0–1) | Edge softness of the highlight. |
| `shimmer_direction` | enum: `left_to_right`, `right_to_left`, `top_to_bottom`, `bottom_to_top`, `start_to_end`, `end_to_start` | `start_to_end`/`end_to_start` follow the layout direction, so the sweep reverses in RTL layouts (Arabic, Hebrew). |
| `shimmer_shape` | enum: `linear`, `radial` | |
| `shimmer_style` | enum: `sweep`, `pulse`, `wave` | Visual animation style. Default `sweep`. |
| `shimmer_use_mask` | boolean | Enables content-aware `PorterDuff` masking. |
| `shimmer_mask_uses_base_color` | boolean | With `shimmer_use_mask`: repaint masked content in the base/highlight colors (skeleton look). |
| `shimmer_auto_skeleton` | boolean | `ShimmerFrameLayout` only: turns descendant `TextView`s/`ImageView`s into skeleton bars while loading (same as calling `AutoSkeleton()`). |
| `shimmer_is_loading` | boolean | Initial `IsLoading`/`State` value. |
| `shimmer_auto_start` | boolean | Whether entering/loading or attachment starts the animator automatically. Set `false` for manual `Start()` control. Default `true`. |
| `shimmer_reduce_motion` | boolean | Forces (or forces off) the static alpha-pulse fallback. If omitted, auto-detected from the system animator setting. |

Any omitted attribute uses the documented theme-aware/default value.

`ShimmerGroup` (and `ShimmerRecyclerView` for timing) reads its own subset of the same attributes:

| Attribute | Type | Notes |
|---|---|---|
| `shimmer_duration` | integer (ms) | Shared sweep duration. Default `1000`. |
| `shimmer_repeat_delay` | integer (ms) | Pause between shared sweeps. |
| `shimmer_stagger_delay` | integer (ms) | Per-child offset for a cascading sweep. `0` (default) keeps children in sync. |
| `shimmer_use_shared_shader` | boolean | `ShimmerGroup` only: share one gradient between identical children. |

## Runtime API reference

### `ShimmerDrawable`

```csharp
bool IsLoading { get; set; }              // setting true starts when AutoStart is enabled
void Start();                              // ensures the animator exists and (re)starts it
void Stop();                               // cancels the animator without resetting state
bool IsStarted { get; }
float Progress { get; set; }               // used by ShimmerGroup when IsExternallyDriven
bool IsExternallyDriven { get; set; }       // true while a ShimmerGroup/ShimmerRecyclerView owns the clock
bool AutoStart { get; set; }               // false stops automatic/running animation

Color BaseColor { get; set; }
Color HighlightColor { get; set; }
void ApplyPalette(ShimmerPalette palette, bool isDarkMode);
float Angle { get; set; }
long Duration { get; set; }
long RepeatDelay { get; set; }
int RepeatCount { get; set; }
ValueAnimatorRepeatMode RepeatMode { get; set; }
float Intensity { get; set; }              // clamped 0..1
float Dropoff { get; set; }                // clamped 0..1
ShimmerDirection Direction { get; set; }
ShimmerDirection ResolvedDirection { get; } // StartToEnd/EndToStart resolved against the layout direction
ShimmerShape Shape { get; set; }
ShimmerStyle Style { get; set; }            // Sweep | Pulse | Wave
bool UseMask { get; set; }
bool ReduceMotion { get; set; }            // static alpha pulse instead of a moving sweep
bool MaskUsesBaseColor { get; set; }       // with UseMask: repaint masked content in base/highlight colors (skeleton look)
bool IsUsingSharedShader { get; }          // true while a ShimmerGroup shares its shader with this drawable
event EventHandler? LoadingStateChanged;   // raised when IsLoading changes
IInterpolator Interpolator { get; set; }
```

### `ShimmerFrameLayout`

```csharp
ShimmerDrawable ShimmerDrawable { get; }
ShimmerState State { get; set; }                                  // Loading | Content | Error
bool IsLoading { get; set; }                                      // convenience wrapper over State
void SetState(ShimmerState state, bool animate = true);
void SetErrorView(View errorView);
void ShowError(string message, string retryText = "Retry", Action? onRetry = null);
void ShowError(string message, string retryText, int iconResId, Action? onRetry = null);
void Pause();                                                     // stop the sweep, keep State as-is
void Resume();                                                    // resume if still Loading
void AutoSkeleton();                                              // skeleton from real TextViews/ImageViews while Loading
void AutoSkeleton(ShimmerSkeletonOptions options);                // custom radius/color, circular images, multi-line text
static void SetAutoSkeletonSkip(View view, bool skip);
static bool IsAutoSkeletonSkipped(View view);
void ApplyPalette(ShimmerPalette palette);
bool ApplyMaterial3Colors();
```

### `ShimmerGroup`

```csharp
long Duration { get; set; }
long RepeatDelay { get; set; }
long StaggerDelay { get; set; }      // per-child offset for a cascading sweep (0 = in sync)
bool UseSharedShader { get; set; }   // share one gradient across identical children
IInterpolator Interpolator { get; set; }
bool IsClockRunning { get; }         // false when nothing is loading or the window lacks focus
```

### `ShimmerTextView` / `ShimmerImageView`

```csharp
ShimmerDrawable ShimmerDrawable { get; }
bool IsLoading { get; set; }               // passthrough to ShimmerDrawable.IsLoading
void Pause();
void Resume();
void ApplyPalette(ShimmerPalette palette);
```

### `ShimmerRecyclerView`

```csharp
bool IsLoading { get; }
bool IsClockRunning { get; }
long Duration { get; set; }
long RepeatDelay { get; set; }
long StaggerDelay { get; set; }
IInterpolator Interpolator { get; set; }
void ShowLoading(int loadingLayoutId, int itemCount = 10);
void ShowLoading(Func<Context, View> viewFactory, int itemCount = 10);
void HideLoading();
```

## Lifecycle & performance

- `ShimmerFrameLayout` (and `ShimmerTextView`/`ShimmerImageView`) automatically stop their sweep in `OnDetachedFromWindow` and whenever visibility changes to anything other than `Visible` (window backgrounded, an ancestor hidden, an off-screen ViewPager page), then resume automatically when visible again — no wiring required.
- All shimmer widgets also pause while the window loses focus (app backgrounded, dialog or notification shade on top) even though they stay attached, and `ShimmerGroup` stops its clock entirely while no child is loading.
- For explicit control (e.g. you want to pause slightly before `OnPause` actually fires), call `Pause()` / `Resume()` directly; both leave `State` untouched, so the placeholder layout doesn't flash.
- `ShimmerDrawable` reuses its gradient color/position arrays and repositions the shader via `Matrix.SetLocalMatrix` — no per-frame allocation. Rebuilding the shader (on color/intensity/dropoff/shape/bounds changes) disposes the outgoing `Shader` rather than leaking it, and mask mode reuses a single cached `PorterDuffXfermode` instead of allocating one per frame.
- Every widget disposes its owned `ShimmerDrawable`/`ValueAnimator`s in its own `Dispose(bool)` override — you don't need to do anything extra, but if you're building a custom widget on top of `ShimmerDrawable` directly, remember that `Cancel()` on a `ValueAnimator` doesn't release it; replace-and-dispose, don't just drop the reference.
- Prefer `ShimmerGroup` over N independent `ShimmerFrameLayout`s when they should look synchronized: it's one `ValueAnimator`, not N.
- In a `RecyclerView`, set all `app:shimmer_*` attributes via XML/style rather than one-by-one in code — `ShimmerFrameLayout.Init()` batches XML attributes into a single shader/animator rebuild, but setting individual properties on an already-inflated drawable rebuilds on each call.
- If the user has disabled system animations, every shimmer widget auto-detects it and falls back to a static alpha pulse (`ReduceMotion`) instead of a moving sweep, so the loading indicator stays legible without violating the user's motion preference. Override with `shimmer_reduce_motion` if you need to force one behavior regardless of the system setting.

## Masking mode

Mask mode uses `Canvas.SaveLayer()` + `PorterDuffXfermode(PorterDuff.Mode.SrcIn)` so the shimmer only appears over pixels your placeholder views already drew — ideal for text-shaped or irregularly-shaped skeletons. Plain mask mode omits the base color, so content is only visible under the moving highlight; set `MaskUsesBaseColor = true` to keep the base color and repaint the masked content as a full skeleton (this is what `AutoSkeleton()` and `ShimmerPresets` use). Trade-offs:

- Requires an extra offscreen layer per frame, so it costs more than overlay mode.
- On some GPU/API-level combinations you may see artifacts; if so, set `shimmer_use_mask="false"` (or `UseMask = false`) and fall back to overlay mode, optionally with `SetLayerType(LayerType.Software, null)`.
- On `ShimmerTextView`/`ShimmerImageView` specifically, mask mode only has something to mask onto if the view already has visible content — real `Text` on a `ShimmerTextView`, or an existing `Drawable`/background on a `ShimmerImageView`. An empty one masks onto nothing (invisible shimmer); use overlay mode (the default) for those cases instead.

## Examples

XML (linear shimmer, mask mode):

```xml
<shimmer.net.widgets.ShimmerFrameLayout
    android:layout_width="match_parent"
    android:layout_height="wrap_content"
    app:shimmer_is_loading="true"
    app:shimmer_use_mask="true"
    app:shimmer_duration="1500"
    app:shimmer_direction="left_to_right"
    app:shimmer_shape="linear"
    app:shimmer_intensity="0.3"
    app:shimmer_dropoff="0.5">

    <!-- placeholder views here -->

</shimmer.net.widgets.ShimmerFrameLayout>
```

Runtime tweaks:

```csharp
var shimmer = FindViewById<Shimmer.NET.Widgets.ShimmerFrameLayout>(Resource.Id.shimmer_main);
shimmer.ShimmerDrawable.Duration = 1200;
shimmer.ShimmerDrawable.Intensity = 0.4f;
shimmer.ShimmerDrawable.Direction = Shimmer.NET.Drawables.ShimmerDirection.TopToBottom;
shimmer.IsLoading = true;
```

State transitions with a retry view:

```csharp
shimmer.State = ShimmerState.Loading;
// ...network call fails...
shimmer.ShowError("Couldn't load your feed.", "Retry", onRetry: () => ReloadFeed());
// ...network call succeeds...
shimmer.SetState(ShimmerState.Content, animate: true);
```

Code-only skeleton, no XML:

```csharp
var list = Shimmer.NET.Helpers.ShimmerPresets.CreateList(this, itemCount: 6, cornerRadius: 12f);
container.AddView(list);
```

A single shimmering label or avatar, no wrapping `ShimmerFrameLayout` needed:

```xml
<shimmer.net.widgets.ShimmerTextView
    android:layout_width="match_parent"
    android:layout_height="wrap_content"
    android:text="Loading your feed..."
    app:shimmer_is_loading="true"
    app:shimmer_use_mask="true" />

<shimmer.net.widgets.ShimmerImageView
    android:layout_width="64dp"
    android:layout_height="64dp"
    android:background="@drawable/avatar_placeholder"
    app:shimmer_is_loading="true"
    app:shimmer_use_mask="true" />
```

## Troubleshooting

- **No animation visible**: confirm `IsLoading`/`State == Loading`, that the container has non-zero bounds, and that the view is actually `Visible` (an invisible view now pauses its sweep by design — see [Lifecycle & performance](#lifecycle--performance)).
- **Visual artifacts in mask mode**: switch to overlay mode (`shimmer_use_mask="false"`) or force a software layer, as described above.
- **`FindViewById` returns `null` for a Material component**: use the concrete type, e.g. `Google.Android.Material.Button.MaterialButton`, not `Android.Widget.Button`.
- **A shimmer removed from a `ShimmerGroup` looks frozen**: fixed in 1.2.0 — removing a child from a `ShimmerGroup` now resets it back to driving its own animator. If you're on an older version, set `shimmerView.ShimmerDrawable.IsExternallyDriven = false` manually after removal.
- **The shimmer isn't sweeping, just pulsing in place**: this is `ReduceMotion` auto-detection, not a bug — it means `Settings.Global.AnimatorDurationScale` is `0` on the device/emulator (common on CI runners and emulators configured for faster UI tests). Set `app:shimmer_reduce_motion="false"` to force the moving sweep regardless of the system setting.

## Contributing

See [library_roadmap.md](library_roadmap.md) for the current feature roadmap and ideas under consideration. Issues and PRs welcome at the [repository](https://github.com/NkkinSoft/Shimmer.NET).

## License

`Shimmer.NET` is released under the [MIT License](LICENSE).

### On-device rendering laboratory

Open **Performance laboratory** in the Android sample. Compare 1, 20 and 100 placeholders in independent or shared-shader overlay/mask modes. The optional 1-second repeat delay exposes redraw suppression without inferring dropped frames from intentional idle periods. Reports contain actual measured Android window-frame timing, process CPU and UI-thread managed allocation counts, with limitations described in [the measurement protocol](docs/rendering-lab.md). Physical-device results are not bundled.
