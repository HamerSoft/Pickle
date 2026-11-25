# 0025. Scenario context

**Status:** Accepted
**Date:** 2026-11-25

## Context

Hooks only saw the *current step* and its result through `IStepContext` (ADR 0016) - there was no
object exposing the scenario's own name, tags, or pass/fail status. Cucumber exposes a `Scenario`
object to hooks; Reqnroll has `ScenarioContext`/`FeatureContext` for exactly this.

Practically, an `[AfterScenario]` hook couldn't write "scenario X failed" to a log, decide to take a
screenshot only on failure, or branch behaviour based on the scenario's tags - all common things to
want in an `AfterScenario` hook specifically.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Decision

A new `IScenarioContext` (`Name`, `Tags`, `Passed`), resolvable via `ScenarioContainer`/constructor
injection from any hook tier, the exact same mechanism `IStepContext` already uses - not a new
`FeatureContainer`-style registration, since it must be *mutated in place* as the scenario
progresses rather than registered once and left alone.

- `PickleScenarioContext` (private, mirroring `PickleStepContext`): `Name`/`Tags` set once at
  construction from `PickleScenarioCase.TestName`/`.Tags`; `Passed` set by `ScenarioRunner.Run`
  immediately before each `hooks.RunAfterScenario(...)` call (including the abandoned-scenario
  `Cleanup()` path, where it is set `false`), from the same `failure` variable the rest of `Run`
  already tracks.
- Registered into the scenario's `ScenarioContainer` at the exact point `IStepContext` already is -
  before `[BeforeFeature]` even runs, so it is resolvable from any hook tier for this scenario.
- `RunAfterFeatureAndRecord` (the forced/backstop `AfterFeature` path, ADR 0017) also registers a
  placeholder `PickleScenarioContext("[AfterFeature, forced]", feature.FeatureTags)` (`Passed` stays
  `null` - there is no one scenario this forced path is "for"), mirroring how it already registers
  a placeholder `IStepContext`. Without this, a mixed-scope `[AfterFeature]` hook injecting
  `IScenarioContext` would resolve fine on the normal path but throw on the backstop path - and
  ADR 0017 already calls that path "the common case under any filter."

## Consequences

- Same read-safety caveat as `IStepContext` (ADR 0016): safe to read synchronously or from within
  the hook/step's own pumped `IEnumerator`, not from a reference stashed and read later - an event
  handler, a delayed callback, or a `Task` continuation may by then reflect a different scenario,
  with no way to tell.
- `Passed` is `null` until the scenario's outcome is known - `true`/`false` only from inside an
  `[AfterScenario]` hook (or the forced `AfterFeature` backstop's placeholder, which is always
  `null`), never inside `[BeforeScenario]`.

## References

- `docs/superpowers/plans/2026-11-24-group-4-hook-system.md`
- `docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md`
- Board card: `Pickle/boards/backlog/done/expose-scenario-context-to-hooks.md`
- `Editor/Execution/ScenarioRunner.cs` (`IScenarioContext`, `PickleScenarioContext`)
