# Shimmer.NET: shared animation lifecycle and draw-work audit

Base: `dd12c53b151e80a1f23f7a8e1ea328fc58ec24b7` (published 2.1.0).

## Findings and fixes

1. Both synchronized clocks could keep running for otherwise inactive placeholders. The group watched IsLoading but not the host's visibility/explicit pause, while RecyclerView watched only whether it had registered hosts. A drawable paused inside a synchronized parent could continue receiving progress. A visibility event now updates clock participation on attach/detach, pause/resume, focus/visibility changes and disposal; loading state is also observed in recycler hosts. Inactive hosts are skipped without changing stagger index ordering or the caller's loading state. No event subscriptions remain after release/disposal.
2. Visible paused children must retain their own gradient: a moving group shader otherwise changes their appearance even if Progress is frozen. Group shader sharing now selects active hosts and releases inactive borrowers before the next shared update. Fixed a related replacement bug: when a previous borrower was detached before replacing the shared shader but did not qualify for the new one, ClearSharedShader used to return early without rebuilding its own shader.
3. Consecutive progress values inside the repeat-delay phase draw exactly the same overlay or mask fill, so they do not need independent invalidations. Equal progress is also a no-op. Entering and leaving the delay still invalidate. External Alpha/appearance changes retain their independent invalidations. The callback clock can continue during an active group's repeat delay; this is reduced *redraw work*, not a claim that the animator stops for every delay.
4. Scrolled-view compositing now restores the Canvas even when drawing throws.

## Evidence

- Baseline host tests: 79/79 on .NET 10 and 11. Candidate host tests: 94/94 on each (188 executions). New tests cover all eight participation combinations, duplicate, active, and delay transitions and a simulated 60 Hz 2-second sweep + 1-second delay.
- This deterministic simulation sends 180 progress updates, of which only 121 need invalidation (59 fewer, 32.8%). It counts decisions, not actual Android frames, battery, JNI elapsed time or GPU work.
- New device self-tests cover group clock stopping when the last loading host pauses or is hidden, restart on show/resume, paused child progress and shared shader ownership, former-borrower rendering after replacement, and recycler clock stop/restart when all visible rows pause. These tests are compiled into the sample; physical verification remains outstanding.
- Local dual-target Release library package built against published 2.1.0 API validation baseline (temporary version override 2.1.1-preview.1); no publication. Final sample ARM64 Debug APK compile/package succeeded with zero warnings and errors; the full Release sample build was stopped after managed compile during packaging and remains unverified, as do on-device execution and hosted CI.
- No claim of measured device jank or native allocation changes. Next: a FrameMetrics benchmark screen and physical low-end/mid-range measurements for overlay/mask paths before attempting hardware-layer/AGSL mask rendering. A MAUI wrapper should follow as a separately scoped feature, with lifecycle and reduced-motion parity.
