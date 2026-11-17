# 0009. Keep generic scanners generic; filter test-only fixtures only at the production call site

**Status:** Accepted
**Date:** 2026-11-15

## Context

`StepRegistry`/`HookRegistry.ScanAssembly` scan an entire assembly with no suite scoping, and
`PickleFeatureRun.For` caches one shared registry per assembly for the whole domain's
lifetime. Pickle's own test-only fixtures (`FakeSteps`, `FakeHooks`, used to unit-test the
registries themselves) carry real `[Given]`/`[BeforeScenario]` attributes, so they would leak
into every real scenario sharing that assembly's cache the moment a concrete `[GherkinSuite]`
marker existed in the test assembly (today prevented only because that marker is deliberately
`abstract`).

Three fixes were considered: a stronger comment near the abstract marker (relies on a future
contributor reading it); a guardrail test that fails if a concrete marker ever appears (catches
the mistake, but only for this repo); or fixing the scanning design itself.

## Decision

Fixed the design, chosen specifically because it closes the same hole for every Pickle
consumer with their own test-only/demo step or hook classes, not just this repository.
`StepRegistry`/`HookRegistry.ScanAssembly` gained an optional `Func<Type, bool> includeType`
filter (default: include everything, so every pre-existing call site - including the
registries' own unit tests, which deliberately scan everything to prove scanning works - is
unaffected). Only `PickleFeatureRun.For`, the one call site that builds the shared production
registry, passes a filter, built from `[PickleIgnore]`.

## Consequences

- A generic scanner's own tests keep proving the generic behavior, untouched by any
  consumer-specific exclusion logic.
- `[PickleIgnore]` is deliberately class-level only and deliberately does **not** exclude a
  type from a direct `ScanAssembly`/`ScanType` call - it exists specifically to keep a
  test-only fixture *type* out of the one shared, cached production path, nothing more.
- Any Pickle consumer with their own demo/test-only step classes gets the same protection by
  tagging them `[PickleIgnore]`, with no framework-side special-casing needed.

## References

- `docs/superpowers/specs/2026-11-15-pickle-ignore-and-disabled-attributes-design.md`
- Done card: `guard-against-shared-registry-leaking-test-only-fixtures.md`
- `Editor/Discovery/PickleIgnoreAttribute` (via `StepRegistry.cs`/`HookRegistry.cs`),
  `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun.For`).
