# MAUI Android wrapper candidate

Stacked on lifecycle/renderer PR #2. New projects only; native core API and existing sample unchanged.
See [wrapper README](../Shimmer.Maui/README.md) for integration examples, exact prerelease dependency, build and device gate. No iOS/Windows/Mac Catalyst claim; no package publish from MAUI CI.

Local verification: 22/22 linked-source policy cases each on .NET 10 and 11; both Android targets compiled and packed with the matching exact prerelease core dependency; package gate rejects duplicate engine payload. The .NET 10 binding family alignment avoids NU1608 without warning suppression. MAUI sample is a separate app ID and consumes packed packages, including compiled XAML loading binding. On-device self-test and visual checks remain mandatory before release. Existing root solution is preserved; the optional MAUI solution lives beside the wrapper.
