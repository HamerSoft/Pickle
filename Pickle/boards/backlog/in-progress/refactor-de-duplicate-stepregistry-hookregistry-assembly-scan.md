---
title: 'Refactor: de-duplicate StepRegistry/HookRegistry assembly scan'
reporter: Ruben Hamers
priority: low
---

## Behaviour

From the /code-review pass. `StepRegistry.ScanAssembly` and `HookRegistry.ScanAssembly`
independently reimplement the same "scan once per assembly, enumerate types/methods with
identical `BindingFlags`, dedup via `HashSet<Assembly>`" skeleton. A fix to the shared scan
logic has to be made in two places and is easy to apply to only one - which is exactly how
the `ReflectionTypeLoadException` gap (already fixed, commit 3390324) ended up present in
both files before being caught by review. The fix reused `StepRegistry.LoadableTypes`
from `HookRegistry` as a small step toward this, but the two `ScanAssembly` methods
themselves are still duplicated.

## Open Questions
