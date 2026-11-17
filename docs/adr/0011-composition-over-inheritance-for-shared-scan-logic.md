# 0011. Prefer composition over inheritance for shared behavior between sibling types

**Status:** Accepted
**Date:** 2026-11-08 (reaffirmed 2026-11-17)

## Context

`StepRegistry.ScanAssembly` and `HookRegistry.ScanAssembly` independently reimplemented the
same "scan once per assembly, enumerate types/methods with identical `BindingFlags`, dedup via
`HashSet<Assembly>`" skeleton - duplication that let a real bug (a `ReflectionTypeLoadException`
gap) get fixed in one copy and missed in the other until review caught it. A later, unrelated
question in this same vein came up while designing the missing-step-snippet feature: should
`StepRegistry.Match` itself learn to build a snippet (coupling matching and snippet-generation
together), or should a separate class own snippet-building, invoked by whichever call site
already has what it needs.

## Decision

Shared behavior between sibling types is factored into a stateless static helper that both
sides call, not a shared base class. `AssemblyScanning` (`internal static class`) holds the
scan skeleton; `StepRegistry`/`HookRegistry` stay unrelated types, each supplying only its own
per-method callback. The same reasoning applied again for the snippet generator: `StepRegistry`
stayed untouched, and a standalone `MissingStepSnippetGenerator` was invoked by the two call
sites that already catch `PickleMissingStepException`, rather than teaching `Match` a new
responsibility and rippling its signature change into every caller (including ones, like
`EventuallySteps`, that don't want snippets at all) and every existing test.

## Consequences

- `StepRegistry` and `HookRegistry` remain independently testable and independently evolvable;
  a change to one's matching semantics can never accidentally reach the other through a shared
  base class.
- A shared helper with no fields of its own sidesteps the CoreCLR static-state risk (ADR 0001)
  entirely - there's no static state to leak across a reload, since all the actual dedup state
  (`HashSet<Assembly>`) stays an instance field on each registry, passed in as a parameter.
- Composition costs a slightly more verbose call site (passing a callback) in exchange for
  zero coupling and zero blast radius on call sites that don't need the new behavior.

## References

- Done card: `refactor-de-duplicate-stepregistry-hookregistry-assembly-scan.md`
- `docs/superpowers/specs/2026-11-17-missing-step-snippet-design.md` - Approaches section.
- `Editor/Discovery/AssemblyScanning.cs`, `Editor/Discovery/MissingStepSnippetGenerator.cs`.
