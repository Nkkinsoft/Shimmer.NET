# Shimmer.NET roadmap

Last refreshed: 2026-10-29, after 1.5.0 (tested on device: self-test 193/193, plus a 2,000-event monkey run with no crashes).

Each item is tagged with a rough size: **S** (an afternoon), **M** (a few days), **L** (a project of its own).

## Next up

These are the most useful items for the effort, in order:

1. **One synchronized clock for `ShimmerRecyclerView` placeholders** (M). It's the most common list pattern, and today it's the least efficient one.
2. **Self-test runner script plus CI** (M). Without them every release relies on running the tests by hand on a phone.
3. **Measure, then speed up, mask mode** (M). It's the most expensive draw path in the library.

## Faster

- **One clock for `ShimmerRecyclerView`** (M). Each placeholder row inflated by `ShowLoading` owns its own `ValueAnimator`, so ten rows means ten animators, and the sweeps drift out of sync. Drive them from one internal clock (the same mechanism `ShimmerGroup` uses), and reuse the group's shared shader for rows of identical size.
- **App-wide shared clock** (M). Optionally run every standalone shimmer from a single `Choreographer` frame callback instead of one `ValueAnimator` each. Shimmers that are visible at the same time would also sweep in sync without needing a `ShimmerGroup`.
- **Cheaper mask mode** (M). Mask mode calls `Canvas.SaveLayer` every frame. Options, in order of risk:
  1. A hardware layer while loading, drawing `SrcIn` straight into it without the extra `SaveLayer`.
  2. On API 33+, an AGSL `RuntimeShader` applied as a `RenderEffect`, so the whole mask runs on the GPU.

  Measure each one against the current path with `FrameMetrics` before switching.
- **Shared shader with stagger** (S). `StaggerDelay` turns sharing off because each child needs its own matrix. From API 29 on, a `Shader`'s local matrix is captured at draw time, so sharing is probably safe there. Verify that with a pixel test, then turn it on for API 29+ only.
- **Frame-time benchmark screen in the sample** (S). Show jank and frame time with `FrameMetrics` for a list of 20 shimmering rows in overlay, mask, and group modes. Without it, every speed claim in the changelog is unmeasured.

## Better looking

- **Pulse mode as a public option** (S). `ReduceMotion` already draws a breathing alpha pulse. Expose it as a style anyone can pick (for example `ShimmerStyle.Pulse`), not only an accessibility fallback.
- **Wave mode** (M). A soft sine-shaped band instead of a hard gradient stripe, for a calmer look.
- **Material 3 colors** (S). An opt-in `UseDynamicColors` that derives base and highlight from `colorSurfaceContainer` and `colorSurfaceContainerHighest`, so shimmers match Material You themes. Keep it opt-in so existing apps don't change color on upgrade.
- **Named palettes** (S). For example `ShimmerPalette.Neutral`, `Warm`, `Cool`, and `HighContrast`, each with a dark-mode pair.
- **Smarter AutoSkeleton** (M):
  - Multi-line text views get one bar per line (from `MaxLines` or the measured line count), with a shorter last line.
  - Square `ImageView`s can render as circles (avatars).
  - Opt out per view with a tag or attribute (for example `app:shimmer_skeleton="skip"`).
  - Configurable corner radius and placeholder color.
- **Seeded last-line widths** (S). `CreateComment` and `CreateGrid` use a fixed 60% last line. A seed parameter could vary widths per row while still giving the same layout each time.
- **Smoother transitions** (M). Content fades in with a slight slide or scale when loading ends. The error state gets an icon override, custom text styling, and optional retry backoff.

## API and XML gaps

- **Code-built placeholders for `ShimmerRecyclerView`** (S). `ShowLoading(Func<Context, View> factory, count)`, so the presets work as list rows without an XML layout.
- **Trimming and AOT** (S). Mark the library `IsTrimmable` and `IsAotCompatible`, and fix any warnings, so apps that trim or publish with Native AOT get no surprises.

## Ecosystem

- **.NET MAUI handler** (L). A `ShimmerView` control with an Android handler. It's where most new .NET Android apps are going, so it would widen adoption the most. iOS could come later, or not at all.
- **Image placeholder helper** (M). Shimmer an `ImageView` until its image loads. Start with a callback-based API that works with any image loader, then add thin adapters for the common .NET loaders.
- **Docs site** (M). Generate API reference from the existing XML docs, plus a gallery of GIFs from the sample app.

## Testing and release

- **One-command self-test runner** (S). A script that installs the sample, keeps the screen awake, launches `--ez autotest true`, waits for `SUMMARY`, and fails on any `FAIL`.
- **Run the self-test only once per launch** (S). The sample re-runs it when the activity is recreated (for example by a config change on screen wake). On 2026-10-29 that ran two overlapping copies and reported 28 false failures.
- **Unit-test project** (M). Pure logic can be tested without a device: progress wrapping (`StaggeredProgress`), gradient stop positions, clamping. Make internals visible to the test assembly.
- **CI workflow** (M). Build both targets on every push, run the self-test on an emulator, and pack plus publish to NuGet on a version tag.

## Housekeeping

- **Drop `net9.0-android`** (S). The SDK now warns that the net9 Android workload is out of support (NETSDK1202). Plan a release that targets net10 only, and add net11 once it's stable. Removing net9 is a breaking change for consumers, so announce it one release ahead.

## Done

- **1.5.0:** `ShimmerGroup.StaggerDelay` (cascading sweep), plus `ShimmerPresets.CreateComment` and `CreateGrid` with a shorter last line.
- **1.5.0:** RTL-aware `StartToEnd`/`EndToStart` directions; XML attributes for `MaskUsesBaseColor`, `AutoSkeleton` and all `ShimmerGroup` settings; the shimmer stays on the visible area of scrolled views.
- **1.5.0:** fewer JNI calls per frame, no gradient rebuild when the drawable only moves, O(n) group child tracking, and AutoSkeleton placeholder disposal.
- **1.4.x:** AutoSkeleton, shared shader, the group clock that stops when idle or unfocused, and hidden shimmers no longer animating. The two-target pack and a trimmed Release build were also validated on a device.
