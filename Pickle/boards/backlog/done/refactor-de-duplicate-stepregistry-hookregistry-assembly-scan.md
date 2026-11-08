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

## Details

Implemented as planned below. New `Editor/Discovery/AssemblyScanning.cs` (`internal static
class AssemblyScanning`) holds `MethodFlags`, `LoadableTypes` (moved verbatim from
`StepRegistry`), and `ScanAssemblyMethods(Assembly asm, HashSet<Assembly> scanned,
Action<MethodInfo> onMethod)`. `StepRegistry.ScanAssembly` and `HookRegistry.ScanAssembly` both
delegate to it, each via a private `ScanMethod(MethodInfo)` callback holding their own
per-method logic (`StepRegistry.ScanType` calls the same `ScanMethod` directly, so its own
public per-type entry point is unaffected). `HookRegistry` no longer reaches into `StepRegistry`
for `LoadableTypes`. No public API changes.

Added `Editor/AssemblyInfo.cs` with `[assembly: InternalsVisibleTo("com.hamersoft.pickle.Tests.Editor")]`
- `AssemblyScanning` is `internal`, and the Tests.Editor asmdef has no visibility into the Editor
asmdef's internals otherwise (the same reason `LoadableTypes` was never unit-tested directly
before this). Not previously used anywhere in this package.

Added `Tests/Editor/Discovery/AssemblyScanningTests.cs` (TDD: written first, watched fail on
`AssemblyScanning` not existing, then again on its inaccessibility before adding
`InternalsVisibleTo`) covering: callback fires for every method across every type in the
assembly; scanning the same assembly twice through the same `HashSet<Assembly>` only invokes the
callback once; two independent `HashSet<Assembly>` instances get independent dedup (no shared
state). Did not add a dedicated test for `LoadableTypes`'s `ReflectionTypeLoadException` handling
- reliably constructing a real partial-load failure in a unit test (vs. relying on disk-based
assemblies with missing dependencies) wasn't worth it for a verbatim move with unchanged
behavior; coverage of that path is unchanged from before this refactor (indirect only, via
`StepRegistry`/`HookRegistry`'s existing `ScanAssembly` tests on the happy path).

Verified: EditMode 90/90 (87 existing + 3 new), PlayMode 6/6.

## Open Questions

- **Composition or inheritance for the shared scan skeleton?** Resolved: composition via a
  stateless static helper, not a shared base class - keeps `StepRegistry`/`HookRegistry` as
  unrelated types, matching the existing `StepRegistry.LoadableTypes` precedent.
- **Is a static type risky given CoreCLR's domain-reload changes (`docs/CORECLR_SUPPORT.md`
  topic #1, `PickleFeatureRun.Cache`)?** Checked: that risk is static *fields* holding
  `Assembly`/`MethodInfo` references across a reload. The new helper has no fields - the
  `HashSet<Assembly>` dedup state stays an instance field on each registry, passed in as a
  parameter, exactly as today. No new static state is introduced.
- **Should `LoadableTypes` move out of `StepRegistry`?** Yes - into the new shared type,
  removing `HookRegistry`'s existing cross-namespace reach into `StepRegistry` for an
  unrelated helper.
- **Collapse the two identical `MethodFlags` `BindingFlags` constants into one?** Yes - a
  single constant on the new shared type, used by both registries.

**Plan:** new `Editor/Discovery/AssemblyScanning.cs` (`internal static class AssemblyScanning`),
holding `MethodFlags`, `LoadableTypes` (moved verbatim from `StepRegistry`), and
`ScanAssemblyMethods(Assembly asm, HashSet<Assembly> scanned, Action<MethodInfo> onMethod)`
(dedup guard + `LoadableTypes` + `GetMethods(MethodFlags)` + callback). `StepRegistry.ScanAssembly`
and `HookRegistry.ScanAssembly` both delegate to it, each with a private `ScanMethod(MethodInfo)`
callback holding their own per-method logic; `StepRegistry.ScanType` keeps iterating
`type.GetMethods(AssemblyScanning.MethodFlags)` and calling the same `ScanMethod`. No public API
changes - `ScanAssembly(Assembly)` and `ScanType(Type)` signatures are unchanged.
