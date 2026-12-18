# Shimmer.NET Roadmap

Shimmer.NET 1.4.0 adds auto-skeletons, shared shaders, and an idle/focus-aware group clock on top of the 1.3.1 reliability work, which focused on activation reliability, lifecycle correctness, resource cleanup, and reproducible packaging. The next milestone should prioritize automated Android verification before expanding the public API.

## Shipped in 1.4.0

- `ShimmerFrameLayout.AutoSkeleton()`: derives a skeleton from real content (rounded placeholder backgrounds on descendant `TextView`/`ImageView`, restored on leaving Loading).
- `ShimmerGroup.UseSharedShader`: one gradient shared by children of identical size and appearance.
- Idle-aware and focus-aware `ShimmerGroup` clock, driven by the new `ShimmerDrawable.LoadingStateChanged` event.
- Window-focus-loss pause for `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView`.
- `ShimmerGroup.Duration`/`RepeatDelay`, repeat-delay handling in groups, and stale-fade-callback fixes (see CHANGELOG).
- `ShimmerDrawable.MaskUsesBaseColor` (skeleton-style masking), used by `AutoSkeleton()` and now by `ShimmerPresets`, whose skeletons previously rendered as a solid block.
- Fixed `ObjectDisposedException` in `ShimmerFrameLayout.SetState` after a non-animated transition.
- Sample app demos for AutoSkeleton and shared shader, plus an on-device self-test (151 checks, all passing on a physical Android 16 device).
- Reproducible-build metadata: SourceLink-style repo URL, embedded untracked sources, `.snupkg` symbols.

## Shipped in 1.3.1

- Added the missing native-handle constructors to the older registered widgets (`ShimmerFrameLayout` and `ShimmerRecyclerView`) and verified that every registered widget now exposes the managed JNI activation path.
- Uses the platform animator-state API for Reduce Motion detection on Android 8+ and makes the legacy settings fallback best-effort, so restricted vendor implementations can no longer abort XML inflation with a wrapped JNI activation error.
- Fixed initial `State`/`IsLoading` synchronization, including the programmatic preset path where the first `IsLoading = true` assignment previously did nothing.
- Made `AutoStart = false` consistent across initialization, attachment, visibility changes, and `ShimmerGroup` release. Changing timing properties no longer restarts a paused or detached animator.
- Fixed drawable alpha tracking and invalidation so state cross-fades start from the actual current alpha.
- Hardened mask compositing so canvas and paint state are restored even if a draw operation throws.
- Fixed nested `ShimmerGroup` hierarchy tracking and ensured removed or disposed descendants leave external-clock mode.
- Hardened `ShimmerRecyclerView` adapter swapping, empty-original-adapter handling, validation, and owned-adapter disposal.
- Added input normalization for invalid animation duration, delay, repeat, progress, intensity, dropoff, direction, shape, and alpha values.
- Pinned the stable .NET 10 SDK, explicit Android API targets, and exact sample dependency versions. AndroidX/Material versions are aligned to avoid RecyclerView and Lifecycle conflicts.

## Shipped in 1.3.0

- Added `ShimmerTextView` and `ShimmerImageView`, sharing the same `app:shimmer_*` attributes and overlay/mask renderer as `ShimmerFrameLayout`.
- Added `ShimmerDrawable.ReduceMotion` and `shimmer_reduce_motion`, with system-setting auto-detection when the XML attribute is omitted.
- Added configurable rounded preset placeholders and a true circular profile avatar.
- Centralized XML parsing in `ShimmerAttributeReader` and compositing in `ShimmerCompositing`.
- Fixed replaced native `Shader`/`ValueAnimator` leaks and removed the per-frame `PorterDuffXfermode` allocation.
- Migrated the solution from `.sln` to `.slnx`.

## Shipped in 1.2.0

- Added theme-aware default colors, lifecycle `Pause()`/`Resume()`, and automatic visibility pausing.
- Added `ShimmerPresets.CreateList`.
- Wired the previously inert `shimmer_auto_start`, `shimmer_base_alpha`, and `shimmer_highlight_alpha` attributes; removed ambiguous `shimmer_enabled`.
- Fixed direct-child cache invalidation and external-clock release in `ShimmerGroup`.

## Feature ideas (not started)

### Performance
- **Hardware-layer the shimmer.** Mask mode calls `SaveLayer` every frame. Cache the placeholder as a bitmap, or use `RenderEffect` on API 31+, to cut overdraw.
- **Auto-skeleton line shaping.** Multi-line bars per `MaxLines`, so a wrap-content text view doesn't collapse while empty.

### Visuals
- **Skeleton shapes.** Rounded text lines with a random last-line width, circles for avatars, `ShimmerPresets.CreateGrid` and `CreateComment`.
- **Wave and pulse modes.** A breathing pulse beyond linear/radial, plus staggered per-row delay in a `ShimmerGroup` for a cascading sweep.
- **Themes.** Material 3 dynamic color (derive from `colorSurfaceContainer`) and a few named palettes.
- **Polished transitions.** Content fade-in with slight slide or scale; error state with retry backoff and an icon override.

### Ecosystem
- **MAUI handler / Compose wrapper** (see priority 4 below).
- **Image placeholder helper.** Coil/Glide-style: shimmer until an image loads.
- **Shared-shader auto mode.** Enable sharing by default once it is proven in instrumentation tests.

## Release gate (carried over from 1.3.1, checked for 1.4.0)

- Reproduce XML inflation in the originally crashing application/device and confirm the complete inner exception disappears.
- ~~Exercise `ShimmerFrameLayout` and `ShimmerRecyclerView` inflation in a trimmed Release build.~~ Done for 1.4.0: the sample's Release (non-debuggable) build passes all 151 on-device self-test checks, including XML inflation of every registered widget, on an Android 16 device.
- Test Reduce Motion both with animator scale disabled and on a device/vendor image that restricts the global-settings read.
- ~~Install Android SDK platform 35 and run the complete multi-target Release build/package validation.~~ Done: API 35 installed, `dotnet pack -c Release` builds both `net9.0-android35.0` and `net10.0-android36.0` (`Shimmer.NET.1.4.0.nupkg` + `.snupkg`, XML docs, README, icon, Android resources).
- Inspect the final `.nupkg` for both `net9.0-android35.0` and `net10.0-android36.0` assets, XML documentation, README, icon, and Android resources before publishing.

## Next priorities

### 1. Android instrumentation and inflation tests

Partly covered: the sample app's `ShimmerSelfTest` now exercises most of this on a device, but it is not yet an automated instrumentation project that runs in CI or on trimmed Release builds.

Add a small instrumentation project that inflates every registered widget from XML and verifies every `app:shimmer_*` attribute reaches the corresponding `ShimmerDrawable` property. Include programmatic state transitions, pause/resume behavior, nested `ShimmerGroup` mutations, RecyclerView adapter ordering, disposal, and trimmed Release activation. This is the highest-priority item because manual gallery testing did not catch prior constructor and attribute-wiring defects.

### 2. CI and package validation

Build both supported target frameworks on a stable SDK, run instrumentation tests on an emulator, create the NuGet package, validate its contents, and fail on compiler/NuGet warnings owned by the project. Keep the known empty-API `BG8601` Android tooling warning documented separately unless the upstream toolchain removes it.

### 3. Public API and compatibility review

Before 2.0, define compatibility rules for target frameworks, minimum Android API, nullable annotations, enum/input validation, and state-transition behavior. Add an API-baseline check so accidental breaking changes are caught during review.

### 4. Cross-platform MAUI integration

Create a separate `Shimmer.NET.MAUI` package with an Android `ViewHandler` over the native widgets. Keep the core Android package dependency-light and measure handler/layout overhead before committing to a shared abstraction.

### 5. MVVM-friendly state binding

Evaluate a minimal binding surface for `ShimmerState` and `IsLoading` without taking hard dependencies on CommunityToolkit.Mvvm or ReactiveUI. Framework-specific adapters should live in companion packages if needed.

### 6. Custom shader extensibility

Explore an `IShimmerShaderFactory` abstraction for branded gradients or noise effects. Require clear ownership/disposal semantics and benchmark it against the existing allocation-free matrix update path before exposing it publicly.

---

The roadmap is community-driven. Feature requests should include the target UI framework, expected Android versions, and a concrete usage example.
