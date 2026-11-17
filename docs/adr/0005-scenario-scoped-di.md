# 0005. Scenario-scoped DI instead of global/static step state

**Status:** Accepted
**Date:** 2026-11-05 (risk sharpened 2026-11-15)

## Context

Step classes often need to share state within one scenario (e.g. an arrange class and an
assert class both needing the same context object). The simplest option - static fields on
the step classes themselves - risks leaking state between scenarios, since Unity reuses the
same AppDomain across an entire test run.

Unity's CoreCLR migration later sharpened exactly why this matters: a script recompile no
longer resets static fields for free the way Mono's full domain reload used to, so any
reliance on "a recompile will clear this" silently stops working under CoreCLR.

## Decision

`ScenarioContainer` is a constructor-injection DI container scoped to exactly one scenario: a
fresh instance per scenario run, self-registering so a step class can resolve the container
itself (what the built-in `Eventually` step uses to resolve its own dependencies).
Constructor cycles are detected and reported as `PickleCircularDependencyException` rather than
stack-overflowing.

## Consequences

- Step classes can share state via constructor injection within a scenario with no risk of
  leaking into the next one, regardless of runtime or whether a recompile happens mid-run.
- Any step/hook class that still keeps its own static state (a counter, a cache) is the
  author's own responsibility to reset explicitly (a `[SetUp]`/`[TearDown]` or
  `BeforeScenario`/`AfterScenario` hook) - Pickle does not, and cannot, reset arbitrary
  user-class statics for them. `README.md`'s `## A note on CoreCLR` exists to flag this.

## References

- `docs/ARCHITECTURE.md` - "Scenario-scoped DI, not global state."
- `docs/CORECLR_SUPPORT.md` - why static state no longer resets for free under CoreCLR.
- `Editor/Discovery/ScenarioContainer.cs`.
