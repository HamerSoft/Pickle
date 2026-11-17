# 0010. Require a mandatory, surfaced reason to disable a step/hook

**Status:** Accepted
**Date:** 2026-11-15

## Context

There was no way to take a step or hook definition out of service - e.g. while its
implementation is broken, or its behavior is under rework - without either deleting it
outright or leaving it in place to produce a bare, unhelpful "missing step" error with no hint
why. Found as a related-but-separate gap while designing the fix for ADR 0009.

Two sub-questions came up: should disabling work at the class level, the method level, or
both; and should the existing `[PickleIgnore]` (ADR 0009) grow method-level granularity too.

## Decision

`[PickleDisabled(string reason)]` can be applied at class level, method level, or both (a
method's own reason wins over its class's when both are present), because the right
granularity depends on the step class's shape: one step class per scenario makes class-level
disabling harmless, but the more common shape - one step class shared across many unrelated
scenarios - means disabling a whole class over one broken method would break every other
scenario using that class too. `[PickleIgnore]` itself stays class-only, by contrast: it exists
specifically to keep a whole test-only fixture *type* out of the production registry (ADR
0009), never to cherry-pick methods within it.

A disabled step's pattern still compiles (so it can still be recognized as *a* match), but the
binding is excluded from live matching; a step whose text would have matched only a disabled
binding gets `PickleDisabledStepException` naming the method and its reason, instead of a
bare `PickleMissingStepException`. A disabled hook is simply skipped. The attribute's mere
presence disables, regardless of whether a reason string was actually supplied (`reason: null`
was initially treated as "not disabled," found and fixed in the final review).

## Consequences

- No step/hook definition needs deleting (losing its history/intent) just to take it
  temporarily out of service.
- A test that hits a disabled step fails with a specific, actionable reason instead of a
  generic "missing step" that looks like a typo.
- A malformed pattern on a disabled step is still reported through `InvalidDefinitions` exactly
  as for a live step - disabling must never hide a broken pattern.

## References

- `docs/superpowers/specs/2026-11-15-pickle-ignore-and-disabled-attributes-design.md`
- Done card: `guard-against-shared-registry-leaking-test-only-fixtures.md`
- `Editor/Discovery/PickleDisabledAttribute`, `PickleDisabledStepException`
  (`Editor/Discovery/StepRegistry.cs`).
