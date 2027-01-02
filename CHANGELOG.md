# Changelog

All notable changes to **Shimmer.NET** will be documented in this file.

## [2.1.2] - 2027-01-02

- Infinite standalone drawables with a nonzero repeat delay reuse their sampled progress and eliminate redundant static-delay redraw requests. The no-delay and finite-animation paths keep their existing behavior.
- Sample app now includes a rendering laboratory: 1, 20 or 100 placeholders with independent/shared clocks and overlay/mask rendering, optional repeat delay, measured Android FrameMetrics and process/UI-thread diagnostics with copyable results.
- Introduced the companion **`Shimmer.NET.Maui` (`2.1.2-preview.1`)** NuGet package for .NET MAUI 10/11 Android (`SkeletonView`, synchronized `ShimmerGroupView`, `ShimmerContentView` with optional cross-fade, native Android handlers, and full `Shimmer.NET` style/palette/Material 3 parity).

## [2.1.1] - 2027-01-02

- The synchronized group and recycler clocks now stop if every loading host is hidden, detached, paused or disposed. A paused child retains its progress and no longer borrows a moving shared shader from siblings. Host lifetime events are unsubscribed on release.
- External progress no longer invalidates for duplicate values or consecutive constant repeat-delay frames; the first entry to and exit from the delay still redraw. At a simulated 60 Hz, a 2s sweep plus 1s delay requests 121 instead of 180 invalidations (not a device frame-rate measurement).
- When a shared shader is replaced, former borrowers that no longer match rebuild their private gradient instead of becoming blank.
- Scroll-offset canvas compositing restores the saved canvas even if drawing throws. Added host policy and device clock lifecycle tests.
- **`ShimmerRecyclerView` hardening & shared shader**: fixed a 60fps clock leak on detach by tracking attach state explicitly, added `Pause()`/`Resume()`, indexed `StaggerDelay` by each `ViewHolder`'s adapter position so multi-widget rows stay synchronized and scrolling never jumps or inverts stagger phase, kept `IsExternallyDriven = true` on recycled placeholder views to avoid per-row animator churn, and wired `UseSharedShader` (`app:shimmer_use_shared_shader`) with single-per-frame matrix updates.
- **Shared-shader & drawable rendering fixes**: `ShimmerDrawable` now tracks the progress value baked into a borrowed shared matrix so direct `Progress` writes always apply their own matrix; draw-time appearance changes (`Angle`, `Direction`, `OnLayoutDirectionChanged`, `Style`, `ReduceMotion`) immediately detach from a shared shader; `ShimmerGroup` requires zero-origin bounds for shared shaders, avoids redundant identity matrix resets on `Pulse`/`Wave`, and seeds newly attached children to the group's current progress; mask-mode `RepeatDelay` now preserves translucent `BaseColor` alpha (`CompositeAlpha`); and `Start()`/`ResetAnimation()` no longer overwrite synchronous `OnAnimationEnd` state when system animations are scaled to `0`.
- **`AutoSkeleton` & `ShimmerFrameLayout` fixes**: first `SetState(ShimmerState.Loading, animate: true)` now fades in smoothly from `0` instead of snapping to `255`; `AutoSkeleton(ShimmerSkeletonOptions)` snapshots options by value so mutating and re-passing the same instance refreshes the skeleton; added `DisableAutoSkeleton()`; and `TextView` compound drawables are preserved for both relative (`drawableStart`/`drawableEnd`) and absolute (`drawableLeft`/`drawableRight`) APIs without clobbering newly assigned icons on restore.
- **Performance & API parity**: cached Material 3 attribute IDs per package in `ShimmerTheme`, cached bounds and RTL direction in `MultiLineSkeletonDrawable`, batched color updates in `ApplyMaterial3Colors()`, added `ApplyMaterial3Colors()` to `ShimmerTextView`, `ShimmerImageView`, and `ShimmerGroup`, added `ShimmerGroup.ApplyPalette(ShimmerPalette)`, added seeded `ShimmerPresets.CreateGrid(..., int seed)`, bumped `PackageValidationBaselineVersion` to `2.1.0`, and hardened CI tag releases with version verification and GitHub Release publishing.

## [2.1.0] - 2026-12-21

### Added

- **Animation styles (`ShimmerStyle` / `app:shimmer_style`)**: choose between `Sweep` (classic directional gradient), `Pulse` (breathing alpha pulse), and `Wave` (smooth sinusoidal wave). `ReduceMotion = true` still enforces the static `Pulse` fallback.
- **Curated color palettes & Material 3 theme tokens**: `ShimmerPalette` (`Neutral`, `Warm`, `Cool`, `HighContrast`), `ShimmerDrawable.ApplyPalette(palette, isDarkMode)`, `ApplyPalette(palette)` on `ShimmerFrameLayout`/`ShimmerTextView`/`ShimmerImageView`, and opt-in `ShimmerFrameLayout.ApplyMaterial3Colors()` (resolves `colorSurfaceContainer` / `colorSurfaceContainerHighest` without a Material Components dependency).
- **Synchronized `ShimmerRecyclerView` with code-behind factories**: `ShimmerRecyclerView` now drives all visible placeholder rows off a single lifecycle-gated clock (`IsLoading`, `IsClockRunning`, `Duration`, `RepeatDelay`, `StaggerDelay`, `Interpolator`, and XML `shimmer_*` clock attributes) and adds `ShowLoading(Func<Context, View> viewFactory, int itemCount = 10)` so `ShimmerPresets` work directly as list rows with no XML.
- **Richer `AutoSkeleton` options**: `ShimmerSkeletonOptions` (`CornerRadiusDp`, `PlaceholderColor`, `CircleForSquareImages`, `MultiLineTextPlaceholders`, `LastLineWidthFraction`), `AutoSkeleton(ShimmerSkeletonOptions)`, and `ShimmerFrameLayout.SetAutoSkeletonSkip(view, skip)` / `IsAutoSkeletonSkipped(view)`.
- **`ShimmerGroup` multi-widget sync & custom interpolator**: `ShimmerGroup` now synchronizes `ShimmerTextView` and `ShimmerImageView` descendants alongside `ShimmerFrameLayout`s, defaults to a linear interpolator matching standalone drawables, and exposes `ShimmerGroup.Interpolator`.
- **Seeded preset widths**: deterministic seeded overloads on `ShimmerPresets.CreateComment`, `CreateMediaRow`, and `CreateMediaList` vary each row's final line width across 40%–85%.
- **Widget parity & custom error icons**: `Pause()` / `Resume()` on `ShimmerTextView` and `ShimmerImageView`, and `ShimmerFrameLayout.ShowError(message, retryText, iconResId, onRetry)`.

### Changed

- **Lower per-frame and startup overhead**: `ShimmerDrawable` and `ShimmerGroup` create native `ValueAnimator` peers lazily on `Start()`; `ShimmerGroup` updates its shared shader only when appearance/layout changes (event-driven instead of per-frame polling) and applies `Shader.SetLocalMatrix` once per tick for all matching children; `ShimmerCompositing` reuses cached drawable bounds; `ShimmerFrameLayout` transitions avoid boxing `Java.Lang.Integer` and skip no-op alpha animators; `ShimmerTheme` uses static `Color` constants instead of `Color.ParseColor` JNI calls; `ShimmerPresets` caches display density/placeholder color and batches mask setup.
- **Expanded host unit tests**: `Shimmer.Tests` now runs 79 pure-C# assertions on both `net10.0` and `net11.0`.

### Fixed

- **Mask mode during `RepeatDelay`**: drawing in mask mode during the repeat-delay tail no longer flashes raw unmasked content.
- **`RepeatMode.Reverse` with `RepeatDelay`**: reverse iterations now sweep backward during the active window and keep the pause at the end of the cycle.
- **Finite `RepeatCount` and empty bounds**: `ShimmerDrawable` now clears its running flag when finite animations end and clears/disposes owned shaders on empty bounds; `IsLoading` changes always invalidate the drawable; overshooting interpolators no longer yield negative pulse alpha; `Angle` rejects `NaN`/`Infinity`.
- **Disposal, leaks & lifecycle**: added `_disposed` guards across all widgets and `ShimmerDrawable`; disposed active `AutoSkeleton` placeholder drawables on `Dispose` and `OnViewRemoved`, skipped `RecyclerView` subtrees, and hid/restored `TextView` hints and compound drawables; canceled in-flight error-view animations, detached re-parented error views, and disposed owned child views; forwarded `defStyleAttr` and disposed `TypedArray` in `ShimmerAttributeReader`; stopped `ShimmerGroup` from recursing into nested groups, respected explicit `Stop()` across re-attach, and added JNI activation constructors on internal listeners and `ShimmerRecyclerView`'s adapter/ViewHolder.
- **Presets RTL & validation**: `CreateProfile` and `CreateComment` now use `SetPaddingRelative` for RTL layouts, and `CreateMediaList` validates `lineCount` and `thumbnailSizeDp` even when `itemCount == 0`.

## [2.0.1] - 2026-11-16

### Fixed

- Apps no longer need preview features to use the library. 2.0.0 was built with `EnablePreviewFeatures`, which marks the assembly `[RequiresPreviewFeatures]`; every consuming project then failed to compile with CA2252 unless it opted in too. The setting and the runtime-only `TieredCompilation*` properties (they have no effect in a library) are removed.

### Changed

- Trimming and AOT analyzers are enabled (`IsTrimmable`, `IsAotCompatible`), so the build reports any trim-unsafe code.
- `global.json` uses the .NET 11 SDK (11.0.100, latest feature band), which builds both `net10.0-android36.0` and `net11.0-android37.0`. The sample app targets `net11.0-android` with the library's minimum of API 24.
- Package validation compares the public API with the published 2.0.0.

## [2.0.0] - 2026-11-13

### Changed

- Targets `net10.0-android36.0` and `net11.0-android37.0` (dropped `net9.0-android35.0`).

## [1.6.0] - 2026-11-10

### Added

- `ShimmerPresets.CreateMediaRow`: a horizontal article/news row skeleton — a rounded-rectangle thumbnail on the leading side and a short ragged headline paragraph beside it. Laid out with start/end padding so the thumbnail falls on the right in RTL (Arabic/Hebrew) layouts.
- `ShimmerPresets.CreateMediaList`: a vertical, `ShimmerGroup`-synchronized list of `CreateMediaRow` rows — the common loading state for a news or search feed, every row sweeping together.
- `ShimmerPresets.CreateChips`: a horizontal row of rounded chip placeholders for a filter/tag/category bar; chips use end margins so the row reads correctly in RTL too.

### Fixed

- `ShimmerGroup` attached while its window was unfocused (e.g. behind a dialog, or in a not-yet-resumed activity) briefly ran its shared clock until the first focus event, because it never seeded its window-focus flag on attach. It now reads `HasWindowFocus` in `OnAttachedToWindow`, matching `ShimmerFrameLayout`.

## [1.5.0] - 2026-10-29

### Added

- `ShimmerGroup.StaggerDelay`: a per-child phase offset in ms for a cascading sweep, so a list ripples top to bottom instead of flashing at once. While it is above 0 the group doesn't share its shader, because each child then needs its own matrix.
- `ShimmerPresets.CreateComment` (avatar, author line, ragged paragraph) and `ShimmerPresets.CreateGrid` (rows x columns of image + caption tiles).
- RTL-aware directions: `ShimmerDirection.StartToEnd` and `EndToStart` (XML `start_to_end`, `end_to_start`) follow the view's layout direction, so the sweep runs right to left in Arabic and Hebrew layouts. `ShimmerDrawable.ResolvedDirection` reports the absolute direction in use.
- New XML attributes: `shimmer_mask_uses_base_color`, `shimmer_auto_skeleton` (applied once the layout's children are inflated), and, for `ShimmerGroup`, `shimmer_duration`, `shimmer_repeat_delay`, `shimmer_stagger_delay` and `shimmer_use_shared_shader`. Before this, `ShimmerGroup` ignored XML attributes entirely.

### Fixed

- A `ShimmerDrawable` whose bounds don't start at (0,0) now draws its gradient on its bounds. Before, the gradient sat at the canvas origin, so a drawable hosted outside the bundled widgets showed a misplaced or missing highlight.
- A scrolled shimmer view (for example a single-line `ShimmerTextView` scrolled horizontally, which happens with long or right-aligned text) drew its shimmer shifted by the scroll offset, and in mask mode clipped it. The shimmer now stays on the visible area.
- `AutoSkeleton` now disposes the placeholder `GradientDrawable` it creates for each view when it leaves Loading. Before, every Loading cycle left one native drawable per text or image view to the GC.
- `ShimmerDrawable` now has the `(IntPtr, JniHandleOwnership)` activation constructor too. The widgets got theirs in 1.3.1 (apps on 1.2.0 crashed at inflation with "Could not activate JNI Handle ... as managed type `Shimmer.NET.Widgets.ShimmerFrameLayout`"); the drawable was the last registered type without one.

### Changed

- All drawables share one stateless `LinearInterpolator` instead of each allocating its own Java object.
- Fewer JNI calls per frame in `ShimmerDrawable.Draw()` (the shader matrix is set in one call, with no separate `Reset()`), and moving a drawable without resizing it no longer rebuilds its gradient or drops a shader shared by its group.
- `ShimmerGroup` compares its old and new child lists in O(n) with a reused set, instead of copying a list and making O(n²) `Contains` calls on every layout pass.

## [1.4.1] - 2026-10-07

### Fixed

- **Hidden shimmers kept animating at 60 fps.** A shimmer hidden with `Visibility = Gone` while still in the Loading state was restarted on attach, on window focus regain, and when any ancestor's visibility changed (the check looked at the changed ancestor, not the shimmer itself). In lists this left an animator calling into managed code every frame for every attached row, a likely contributor to UI-thread ANRs on low-memory devices. `ShimmerDrawable` now has a `HostVisible` gate that blocks the animator from starting; `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView` keep it in sync with the view's real visibility (attached, shown, and window focused). `ShimmerGroup`'s shared clock also stops while the group is hidden. `Pause()`/`Resume()` are unchanged.

### Changed

- Lower per-frame overhead for visible shimmers: the `base.Draw` callback passed to `ShimmerCompositing` is allocated once instead of every frame, `Draw()` reads size and running state from cached managed fields instead of calling into Java, and the paint alpha is only set when it changes.

## [1.4.0] - 2026-09-21

### Added

- **`ShimmerFrameLayout.AutoSkeleton()`**: derives a skeleton from the layout's real content. While in the Loading state every descendant `TextView`/`ImageView` gets a rounded placeholder background with its text/image hidden, and everything is restored on leaving Loading (works across repeated Loading/Content/Error cycles). The view tree and layout params are untouched; nested Shimmer widgets are skipped.
- **`ShimmerGroup.UseSharedShader`**: the group builds one gradient shader and shares it with children of identical size and appearance instead of each allocating its own; children that differ keep their own shader.
- **Idle and focus-aware group clock**: `ShimmerGroup` now runs its shared animator only while attached, window-focused, and at least one child is loading. New `ShimmerDrawable.LoadingStateChanged` event lets the group start/stop the clock as children change state.
- **Pause on window focus loss**: `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView` stop sweeping while the window loses focus (app backgrounded, dialog or shade on top) and resume when it returns.
- **`ShimmerDrawable.MaskUsesBaseColor`**: with `UseMask`, keeps the base color so masked content is repainted as a full skeleton and the area outside it stays untouched (plain mask mode drops the base color, so content is only visible under the highlight). Used by `AutoSkeleton()` and `ShimmerPresets`.
- Diagnostics: `ShimmerGroup.IsClockRunning` and `ShimmerDrawable.IsUsingSharedShader`.
- **Sample app**: AutoSkeleton and Shared Shader demos, plus an on-device self-test (`ShimmerSelfTest`, 151 checks covering XML attribute wiring, states, lifecycle, groups, shared shader pixel equivalence, AutoSkeleton pixels, RecyclerView, presets, and input normalization). Run it with `adb shell am start -n <activity> --ez autotest true` and read logcat tag `ShimmerTest`.
- `ShimmerGroup.Duration` / `ShimmerGroup.RepeatDelay`: the shared clock was previously fixed at 1000 ms with no way to configure it.
- Reproducible-build/debugging metadata: SourceLink-style repo URL publishing, embedded untracked sources, and `.snupkg` symbol packages.

### Fixed

- **`ShimmerFrameLayout.SetState` crashed with `ObjectDisposedException`** on a later transition (e.g. `animate: false`): the outgoing state animator was disposed but the field kept pointing at it. Found by the on-device self-test.
- **`ShimmerPresets` skeletons rendered as one solid block** (overlay mode painted the base color over the placeholder shapes). Presets now use mask mode with the base color kept.
- `ShimmerGroup` no longer forces children in the Content state to redraw on every tick (`ShimmerDrawable.Progress` only invalidates while loading), and it now honors the repeat-delay phase instead of clamping progress to 1.
- Interrupting the Loading -> Content fade with a new state no longer fires a stale end callback that stopped and restarted the sweep.
- `ShowError` now uses density-independent sizes (it used raw pixels, so it looked tiny on high-density screens) and theme-aware icon/text/button colors in dark mode.
- `PackageProjectUrl` metadata was written as the invalid `ProjectUrl`, so the NuGet project link was missing.

### Changed

- `ShimmerGroup` now refreshes its tracked-children cache eagerly on add/remove/layout (not lazily on the next tick), since the clock may be stopped while nothing is loading.
- Per-frame animator reads use `AnimatedFraction` instead of `AnimatedValue`, avoiding a boxed `Java.Lang.Float` allocation per frame in `ShimmerDrawable` and per tick in `ShimmerGroup`.
- `Dp` conversion moved into the shared `ShimmerTheme` helper.
- `global.json` now pins SDK 10.0.400 (10.0.302 was not installable here).
- Package version bumped to 1.4.0.
- `library_roadmap.md` now lists every shipped feature (1.2.0 through the unreleased work above) and a "Feature ideas" section for what is not built yet.

## [1.3.1] - 2026-08-02

### Fixed

- Added the missing native-handle constructors required for managed JNI activation to the older `ShimmerFrameLayout` and `ShimmerRecyclerView` widgets; all registered widgets now expose this activation path.
- Uses the platform animator-state API for Reduce Motion detection on Android 8+ and guards the legacy global-settings fallback against vendor/device `SecurityException`s, so detection cannot abort XML inflation.
- Fixed the initial `ShimmerFrameLayout.State`/`IsLoading` mismatch that made the first programmatic `IsLoading = true` call a no-op.
- Preserved the real animator running state when timing properties change, so paused or detached shimmers no longer restart unexpectedly. `AutoStart = false` is now honored during loading and attachment.
- Fixed drawable alpha reporting/invalidation so Loading/Content cross-fades begin from the actual current alpha.
- Preserved each content child's original visibility across the Error state and fixed error-view replacement while already showing an error.
- Restored canvas and paint state with `finally` in mask compositing, including when drawing throws.
- Fixed `ShimmerGroup` tracking for nested hierarchy changes and released removed/disposed descendants from external-clock mode.
- Made `ShimmerRecyclerView.HideLoading()` safe with no original adapter and when callers install their real adapter before hiding; owned placeholder adapters are now disposed.
- Validated/clamped invalid animation inputs and rejected invalid RecyclerView layout/count arguments early.

### Changed

- Pinned the repository to the stable .NET 10 SDK and explicit Android target API levels for reproducible builds.
- Aligned and pinned sample AndroidX/Material dependencies, removing wildcard versions and RecyclerView/Lifecycle version conflicts.
- Converted preset geometry to density-independent dimensions and added argument validation so presets scale consistently across devices.

## [1.3.0] - 2026-07-30

### Added

- **`ShimmerTextView` / `ShimmerImageView`**: single-view `TextView`/`ImageView` subclasses that own their own `ShimmerDrawable` and mask/overlay compositing directly, so a lone shimmering label or thumbnail no longer needs a wrapping `ShimmerFrameLayout`. Share the same `app:shimmer_*` attribute surface as `ShimmerFrameLayout`.
- **`ShimmerDrawable.ReduceMotion`** (backed by the new `shimmer_reduce_motion` XML attribute): auto-detected from `Settings.Global.AnimatorDurationScale` when not explicitly set; swaps the moving sweep for a static, centered alpha pulse for users who have disabled system animations.
- **`cornerRadius` parameter on `ShimmerPresets.CreateProfile`/`CreatePost`/`CreateList`**: skeletons now use `GradientDrawable` placeholders (a real circular avatar in `CreateProfile`, rounded rectangles elsewhere) instead of plain rectangular `View`s.

### Changed

- Centralized `app:shimmer_*` XML attribute parsing into a new internal `ShimmerAttributeReader` helper, shared by every widget, so a newly-declared attribute only needs wiring up once instead of once per widget.
- Extracted the overlay/mask `Draw()` compositing logic into a new internal `ShimmerCompositing` helper, shared by `ShimmerFrameLayout`, `ShimmerTextView`, and `ShimmerImageView`; its `PorterDuffXfermode` is now a single cached instance instead of being allocated on every frame.
- Migrated the repo solution file from `Shimmer.NET.sln` to `Shimmer.NET.slnx`.

### Fixed

- **Leaked `Shader` on every `ShimmerDrawable.UpdateShader()` rebuild**: the outgoing gradient shader (a native Skia object) was dropped instead of disposed on every color/intensity/dropoff/shape/bounds change. Now explicitly disposed.
- **Leaked `ValueAnimator` on every `ShimmerFrameLayout` Loading/Content transition**: the outgoing `_stateAnimator` was only cancelled, never disposed; `Dispose(bool)` didn't touch it either. Both now dispose it properly.
- **`ShimmerGroup` had no `Dispose` override**: its shared `_valueAnimator` was never explicitly released when the group was torn down. Added.

## [1.2.0] - 2026-07-24

### Changed

- **`LangVersion` pinned to `14.0`** (previously `latest`). `ShimmerDrawable`'s `IsExternallyDriven`, `Progress`, `IsLoading`, and `Interpolator` properties now use the C# 14 `field` keyword instead of separate private backing fields; `AutoStart` is now a plain auto-property. Properties still touched directly by `ApplyInitialAttributes` (`BaseColor`, `Intensity`, `Direction`, etc.) intentionally keep explicit backing fields, since that method bypasses per-property side effects (`UpdateShader`/`ResetAnimation`) by design — see `Shimmer/Drawables/ShimmerDrawable.cs`.

### Added

- **`ShimmerFrameLayout.Pause()` / `Resume()`**: Lifecycle-friendly wrappers for stopping and restarting the sweep without disturbing `State` — wire these to `Activity`/`Fragment` `OnPause`/`OnResume`.
- **Auto-pause on visibility change**: `ShimmerFrameLayout` now stops its sweep automatically whenever it (or an ancestor) becomes invisible/gone — e.g. the host `Activity` is backgrounded, or the view sits on an off-screen ViewPager page — and resumes it when visible again, saving CPU with zero code changes required.
- **`ShimmerPresets.CreateList(context, itemCount)`**: The "List" skeleton preset promised alongside Profile and Post in 1.1.0 but never implemented. Builds a `ShimmerGroup` of synchronized post-card rows.
- **`ShimmerDrawable.AutoStart`**: New public property backing the previously inert `shimmer_auto_start` XML attribute.
- Wired up `shimmer_auto_start`, `shimmer_base_alpha`, and `shimmer_highlight_alpha` — all three were declared in `attrs.xml` but silently ignored by `ShimmerFrameLayout.Init()`. They now flow through to `ShimmerDrawable` as documented.

### Fixed

- **`ShimmerGroup` stale child cache**: the tracked-children cache was only invalidated via the single-child `AddView`/`RemoveView` overrides, so `RemoveViewAt`/`RemoveAllViews`/`RemoveViews` left removed views cached indefinitely, still receiving `Progress` updates. Now invalidated via `OnViewAdded`/`OnViewRemoved`, which Android guarantees fire for every removal path.
- **`ShimmerGroup` children stuck externally-driven**: a `ShimmerFrameLayout` removed from a `ShimmerGroup` kept `IsExternallyDriven = true` forever, freezing its shimmer at the last-received progress value with no way to resume its own animation. Removal now resets the flag so the child resumes driving itself.

### Removed

- **`shimmer_enabled`** XML attribute: it was declared in `attrs.xml` but never parsed or mapped to any runtime concept, and its intent overlapped ambiguously with `shimmer_is_loading`/`State`. Use `shimmer_is_loading` (or `ShimmerFrameLayout.State`) instead.

## [1.1.0] - 2026-03-26

### Added

- **Mask Mode (`shimmer_use_mask`)**: Support for `PorterDuff.Mode.SrcIn` content-aware masking. The shimmer effect now precisely highlights text and view bounds without altering the transparent background.
- **Synchronized Sweeping (`ShimmerGroup`)**: A new container that synchronizes the `ValueAnimator` clocks of all child shimmers, achieving a perfectly unified sweep across complex layouts.
- **Automated State Transitions (`ShimmerState`)**: Integrated `Loading`, `Content`, and `Error` states directly into `ShimmerFrameLayout` with built-in professional alpha cross-fading.
- **Dynamic Error Layouts (`ShowError`)**: Easily inject a rich "Failed to Load" view featuring a localized message and a retry button directly over the shimmer block.
- **Instant Code Presets (`ShimmerPresets`)**: New factory methods to dynamically generate skeleton loading patterns (Profile, List, Post) without writing custom XML.
- **Auto-Dark Mode Scaling**: Skeletons generated via `ShimmerPresets` now gracefully adapt to the OS `UiMode` without hardcoded colors.
- **`ShimmerRecyclerView` Helper Widget**: Rapidly swap lists between `ShowLoading(layoutId)` and real-data adapters.

### Changed

- Improved overall rendering performance by halting inner `ValueAnimators` when managed by `ShimmerGroup` or when exiting the `Loading` state.
- Removed arbitrary UI padding and optimized the layout pass pipeline.

## [1.0.0] - 2026-03-26

### Added

- Initial release of the pure C# Shimmer library.
- `ShimmerDrawable` core engine with `ValueAnimator` support.
- `ShimmerFrameLayout` widget for easy XML integration.
- `IsLoading` bindable property for skeleton loading patterns.
- Full XML attribute support for customization.
- Support for .NET 8, 9, and 10 Android.
- MIT License.
