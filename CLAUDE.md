# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

`Shimmer.NET` (NuGet package id `Shimmer.NET`, assembly/root namespace `Shimmer.NET`) is a pure C# shimmer/skeleton-loading library for .NET Android. It's a from-scratch reimplementation (no Java/Kotlin bindings) providing content-aware masking, synchronized multi-view sweeping, and loading/content/error state transitions.

## Project layout — read this before touching build files

The repo root solution is `Shimmer.NET.slnx` (migrated from the old `Shimmer.NET.sln` via `dotnet sln migrate`; the `.sln` is deleted — don't recreate it), which wires together the library, sample and host-test projects:
- `Shimmer/Shimmer.csproj` — the library. `TargetFrameworks`: `net10.0-android36.0;net11.0-android37.0`. `PackageId`: `Shimmer.NET`, currently version 2.1.0 (published baseline). This is the project actually built/packed and the one README examples refer to.
- `Shimmer.Tests/Shimmer.Tests.csproj` — pure C# host checks on .NET 10 and 11.
- `Shimmer.Sample/Shimmer.Sample.csproj` — the demo Android app (`OutputType=Exe`), building `net11.0-android` (minimum API 24, same as the library). It references the library via `ProjectReference` to `..\Shimmer\Shimmer.csproj`.

(A previous pass through this repo removed several stale duplicate project/solution files that used to live alongside these — a second `Com.Nkkinsoft.Shimmer.csproj`/`.slnx` under `Shimmer/`, an unreferenced `Shimmer.Sample/Shimmer/` folder with its own csproj, two redundant `.sln` files under `Shimmer.Sample/`, and (in a later pass) an unrelated nested git repo named `Shimmer.NET/` that had been checked out at the repo root. If something like that reappears, it's not part of the real build graph — only the three projects above are.)

When asked to change library source, edit files under `Shimmer/Drawables`, `Shimmer/Widgets`, `Shimmer/Helpers`, `Shimmer/Resources` — these are picked up by `Shimmer.csproj`'s default SDK globbing (no explicit `<Compile Include>` restricting it).

The repository `global.json` selects the .NET 11 SDK (11.0.100, `latestFeature`), which builds both targets; the .NET 10 SDK cannot build `net11.0-android37.0`. Never set `EnablePreviewFeatures` in the library: it stamps `[RequiresPreviewFeatures]` on the assembly and breaks every consumer with CA2252 (this shipped in 2.0.0 and was fixed in 2.0.1). Runtime knobs such as `TieredCompilation*` do nothing in a library either.

## Build / run

Requires the .NET Android workload (`dotnet workload install android`) — use the SDK selected by global.json.

```
# build everything (library + sample)
dotnet build "Shimmer.NET.slnx"

# build just the library
dotnet build Shimmer/Shimmer.csproj

# build/deploy the sample app to a connected device or running emulator
dotnet build Shimmer.Sample/Shimmer.Sample.csproj -t:Run -f net11.0-android

# produce the NuGet package
dotnet pack Shimmer/Shimmer.csproj -c Release
```

Host tests live in `Shimmer.Tests` and run on .NET 10 and 11; run both before packing. Android verification additionally uses the sample app (`Shimmer.Sample`), which includes an on-device self-test (`Shimmer.Sample/ShimmerSelfTest.cs`, ~150 checks incl. pixel comparisons). Deploy with `dotnet build Shimmer.Sample/Shimmer.Sample.csproj -t:Install`, then run `adb shell am start -W -n Com.Nkkinsoft.Shimmer.Sample/crc64eee2e513af60c8dc.MainActivity --ez autotest true` (keep the phone awake and the app in front) and read `adb logcat -d -s ShimmerTest:I`; `--es demo autoskeleton|shared` opens the new demos directly. Extend the self-test when adding features. Also, the sample app's gallery, which has a "gallery" of demo screens driven from `MainActivity.cs` (profile/post/grid/card/skeleton samples, a RecyclerView loading demo, a `ShimmerGroup` sync demo, a `ShimmerState` transition demo, a preset demo, and a live control panel for tweaking duration/intensity/dropoff/direction/shape/interpolator at runtime).

## Architecture

Core pieces build on top of each other:

1. **`Drawables/ShimmerDrawable.cs`** — the core engine. A `Drawable` + `ValueAnimator.IAnimatorUpdateListener` that builds a `LinearGradient`/`RadialGradient` shader (base → highlight → base color stops positioned from `Intensity`/`Dropoff`, using reusable `int[3]`/`float[3]` fields rather than allocating fresh arrays on every rebuild) and repositions it every animation tick via `Matrix.SetLocalMatrix` (no per-frame allocation). `UpdateShader()` disposes the outgoing `Shader` before replacing it — shaders wrap native Skia objects and aren't GC-tracked by the runtime. Direction (`LeftToRight`/`RightToLeft`/`TopToBottom`/`BottomToTop`, plus RTL-aware `StartToEnd`/`EndToStart` resolved via `ResolvedDirection` from the layout direction each widget pushes in `OnRtlPropertiesChanged`) and shape (`Linear`/`Radial`) are separate enums. Color/intensity/dropoff/shape/mask setters call `UpdateShader()` + `InvalidateSelf()`; `Angle` only calls `InvalidateSelf()` since it just feeds the per-frame rotation matrix in `Draw()`, not the gradient itself. Timing setters (`Duration`, `RepeatDelay`, `RepeatCount`, `RepeatMode`, `Interpolator`) call `ResetAnimation()`, which tears down and rebuilds the `ValueAnimator` (preserving whether it was running). `RepeatDelay` is implemented by extending the animated range past `1.0` — `Draw()` treats any value `> 1f` as a no-op "waiting" phase.
   - `IsExternallyDriven` + the `Progress` property let an outside clock (see `ShimmerGroup`) drive the shimmer directly instead of the internal `ValueAnimator`; setting it to `true` stops the internal animator.
   - `ReduceMotion` (backs `shimmer_reduce_motion`, auto-detected from `Settings.Global.AnimatorDurationScale` via `ShimmerTheme.IsReducedMotionEnabled` unless the XML attr overrides it) switches `Draw()` from the sweeping translation to a static centered gradient with `_shimmerPaint.Alpha` pulsed via a triangle wave — draw-time only, no shader rebuild. `SetAlpha(int)` tracks the externally-requested alpha (`_externalAlpha`) separately from whatever the pulse temporarily sets the paint to, so it doesn't fight `ShimmerFrameLayout`'s Loading/Content cross-fade.
   - `internal ApplyInitialAttributes(...)` sets every field directly and performs exactly one `UpdateShader()`/`ResetAnimation()` pass — used by every widget's `Init()` (via `ShimmerAttributeReader`) so applying a whole batch of XML attributes doesn't recreate the `ValueAnimator` once per attribute.

2. **`Widgets/ShimmerFrameLayout.cs`** — a `FrameLayout` (`[Register("shimmer.net.widgets.ShimmerFrameLayout")]`, so XML layouts reference it by that lowercase Java-style name even though the C# namespace is `Shimmer.NET.Widgets`) that owns one `ShimmerDrawable` and:
   - In `Init()`, calls `ShimmerAttributeReader.Read(Context, attrs)` (see below) and applies the result in a single `ShimmerDrawable.ApplyInitialAttributes(...)` call.
   - Renders via `ShimmerCompositing.Draw(...)` (see below) — plain overlay, or mask mode when `UseMask` + `IsLoading` are both true.
   - Owns a `ShimmerState` (`Loading`/`Content`/`Error`) state machine in `SetState()`, cross-fading the drawable's alpha via its own `ValueAnimator` and toggling child/error-view visibility. Each transition disposes the outgoing `_stateAnimator` (cancel alone doesn't release the native peer) before building the next one; `Dispose(bool)` does the same for whichever one is still live. `AutoSkeleton()` swaps descendant `TextView`/`ImageView` backgrounds (and hides text/image) while `Loading`, in mask mode with the base color kept; restored on leaving Loading. `_stateAnimator` must be nulled after disposal. `ShowError(message, retryText, onRetry)` builds and injects a generated error view (icon + text + optional retry button) and transitions to `Error`.

   - New in 1.4.0: `MaskUsesBaseColor` (with `UseMask`, keeps the base color so masked content is repainted as a skeleton; plain mask mode drops it, which makes content visible only under the highlight), `LoadingStateChanged` event, and `SetSharedShader`/`ClearSharedShader` (borrowed shader, never disposed by the drawable; `UpdateShader()` drops the borrow). `BuildShader` is the static shader factory used by `ShimmerGroup`.

3. **`Widgets/ShimmerGroup.cs`** — a `LinearLayout` that runs a single shared `ValueAnimator`. It maintains a flattened `List<ShimmerFrameLayout>` of descendants (`_trackedChildren`), rebuilt lazily (`_childrenDirty`) only when `AddView`/`RemoveView` fire, rather than re-walking the whole view tree on every animation tick. The clock runs only while attached + window-focused + at least one child `IsLoading` (`UpdateAnimatorRunningState`), and the child cache is refreshed eagerly in `OnViewAdded`/`OnViewRemoved`/`OnLayout` because a stopped clock produces no ticks to notice changes. `UseSharedShader` builds one shader from the first laid-out child and lends it to children with identical size + appearance. `StaggerDelay` (1.5.0) offsets the n-th child by n steps for a cascading sweep and disables sharing while above 0. Since 1.5.0 the group also reads `shimmer_duration`/`shimmer_repeat_delay`/`shimmer_stagger_delay`/`shimmer_use_shared_shader` via `ShimmerAttributeReader.ReadGroup`. On each tick it flips any tracked child's drawable to `IsExternallyDriven = true` and pushes the shared `Progress` value into it — this is how multiple independent shimmer views get a perfectly synced sweep. `Dispose(bool)` cancels and disposes `_valueAnimator`.

4. **`Widgets/ShimmerRecyclerView.cs`** — a thin `RecyclerView` wrapper: `ShowLoading(layoutId, count)` swaps in a throwaway `Adapter` that inflates `layoutId` `count` times with no data binding (pure placeholders); `HideLoading()` restores the adapter that was set before `ShowLoading` was called.

5. **`Widgets/ShimmerTextView.cs`** / **`Widgets/ShimmerImageView.cs`** — single-view `TextView`/`ImageView` subclasses that each own their own `ShimmerDrawable` directly, for cases where wrapping a `ShimmerFrameLayout` around one child is unnecessary XML depth. Same `Init()`/`ShimmerAttributeReader`/`ShimmerCompositing`/dispose pattern as `ShimmerFrameLayout`, just without the `ShimmerState` machine (they're leaf placeholders, not containers with error states). Mask mode on these only shows anything over pixels the view already renders (existing text/background/image) — an empty `TextView`/imageless `ImageView` has nothing to mask onto, so it stays attribute-driven and defaults to off (overlay) rather than being forced on.

6. **`Helpers/ShimmerAttributeReader.cs`** — parses the `ShimmerFrameLayout` declare-styleable (Android styleable attribute IDs aren't tied to a specific view type, so every widget above reuses this same reader/int-array) into a `ShimmerAttributeSet` with every value fully resolved (theme-fallback colors, alpha overrides, reduce-motion detection all applied). Added specifically so a newly-declared `shimmer_*` attribute only needs wiring up once for every widget to pick it up — see the "declared but inert" note below.

7. **`Helpers/ShimmerCompositing.cs`** — the shared overlay/mask `Draw()` body (offset by the caller's cached `ScrollX`/`ScrollY`, since `View.Draw`'s canvas is pre-translated by the scroll) (`Canvas.SaveLayer()` + a cached `static readonly PorterDuffXfermode(PorterDuff.Mode.SrcIn)` — not reallocated per frame — + base draw + shimmer draw + restore), used by `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView`.

8. **`Helpers/ShimmerPresets.cs`** + **`Helpers/ShimmerTheme.cs`** — `ShimmerTheme` is the shared internal helper for dark-mode detection (`Configuration.UiMode`), theme-aware color defaults, and `IsReducedMotionEnabled` (reads `Settings.Global.AnimatorDurationScale`). `ShimmerPresets` has static factory methods (`CreateProfile`, `CreatePost`, `CreateList`) that build a `ShimmerFrameLayout` + placeholder views entirely in code (no XML), using `GradientDrawable` (oval for the avatar, rounded-rect elsewhere via an optional `cornerRadius` parameter) rather than plain rectangular `View`s.

## Conventions worth preserving

- Every `[Register("shimmer.net.widgets.X")]`-annotated widget needs the standard three Android view constructors (`Context`, `Context+IAttributeSet`, `Context+IAttributeSet+int defStyleAttr`) — follow the existing widgets' pattern for new ones.
- New `ShimmerDrawable` visual properties should clamp with `Math.Clamp` where a 0–1 range applies (see `Intensity`, `Dropoff`) and call `UpdateShader()` + `InvalidateSelf()`; new timing properties should call `ResetAnimation()`.
- New XML-configurable properties need a matching `<attr>` added to `Shimmer/Resources/values/attrs.xml` inside the `ShimmerFrameLayout` `declare-styleable`, plus parsing in `ShimmerAttributeReader.Read()` — and must actually be read there and threaded through to `ShimmerDrawable`; a declared-but-unwired attr is a recurring bug class in this codebase (`shimmer_repeat_mode`, `shimmer_auto_start`, `shimmer_base_alpha`/`shimmer_highlight_alpha` all shipped inert before being wired up). Because `ShimmerFrameLayout`/`ShimmerTextView`/`ShimmerImageView` all route through the same reader now, a new attr only needs wiring in one place to reach every widget.
- Any object wrapping a native Android/Skia peer (`Shader`, `ValueAnimator`, `Drawable`, etc.) that gets replaced rather than mutated in place must have its old instance explicitly `Dispose()`d, not just dropped — `Cancel()` on a `ValueAnimator` does not release it, and disposal isn't otherwise GC-tracked promptly on this binding layer. This has been the most common source of leaks in this codebase (`ShimmerDrawable`'s `_shader`, `ShimmerFrameLayout`'s `_stateAnimator`, `ShimmerGroup`'s missing `Dispose` override).
- `LangVersion` is `latest` (C# 15 with the .NET 11 SDK). Keep code compiling for the `net10.0` target too: C# 15 union types need .NET 11 runtime types, so don't use them while `net10.0` is targeted. Properties whose backing storage is *only* read/written from within their own accessors (e.g. `Progress`, `IsLoading`, `Interpolator`) should use the C# 14 `field` keyword instead of a separate private field. Properties that `ApplyInitialAttributes` sets directly (`BaseColor`, `Intensity`, `Direction`, etc.) must keep an explicit private field — that method intentionally bypasses each property's setter to avoid triggering `UpdateShader()`/`ResetAnimation()` once per attribute, so `field` (which is only visible inside its own property) isn't usable there.

## Current performance audit

See `docs/performance-audit-2026-12-27.md` for the shared-clock lifecycle and redundant redraw work, reproducible host checks, on-device gates, and next FrameMetrics / MAUI priorities. Do not claim physical device speed or publish a new package until applicable checks pass.
