# 0016. BeforeStep/AfterStep hooks

**Status:** Accepted
**Date:** 2026-11-18

## Context

`HookRegistry` (`Editor/Execution/HookRegistry.cs`) only knew `[BeforeScenario]`/`[AfterScenario]`.
`ScenarioRunner.Run` (`Editor/Execution/ScenarioRunner.cs`) ran those once each, before and after
the whole per-step loop - nothing ran around an *individual* step. A team debugging an intermittent
UI scenario wants to screenshot or log timing after every step to narrow down where things go
wrong; today that means duplicating logging code into every step method, since nothing generic
wraps each step. Found while comparing Pickle against Cucumber (step-scoped `Before`/`After`) and
Reqnroll (`[BeforeStep]`/`[AfterStep]`), both of which support this.

## Decision

`HookRegistry` grows two more hook pairs (`_beforeSteps`/`_afterSteps`, reusing the existing
`HookEntry` struct, `Matches`/`NormalizeTags`, and `RunAndRethrow`/`RunHooks`) rather than a second
registry - the same assembly scan already visiting every method for the scenario-hook attributes
now checks two more attribute types on that same visit.

- `[BeforeStep]`/`[AfterStep]` hook methods take **no parameters** (matching every existing Pickle
  hook); a hook learns the current step and outcome through a new, `ScenarioContainer`-resolvable
  `IStepContext`, the same constructor-injection mechanism `EventuallySteps` already uses for
  `IStepClock` - not a method parameter list, and not NUnit's `TestContext` (read-mostly, scoped at
  the whole-scenario level).
- Tag-scoped the same OR-over-a-tag-list way `[BeforeScenario]`/`[AfterScenario]` already are (ADR
  0014), matched against the running scenario's tags - no separate per-step targeting mechanism.
- `AfterStep` always runs for the step it wraps, whether that step passed, failed, or never ran
  because its own `BeforeStep` hook failed - the hook pair's main value (seeing exactly the step
  that failed), not an edge case. A failing `BeforeStep` hook behaves like the step itself failing:
  the step's own action never runs, the failure is recorded against that step, and the scenario
  stops there - after `AfterStep` still runs for it. A failing `AfterStep` hook stops the scenario
  too, even when the step it just ran after passed.
- `ScenarioRunner.Run`'s per-step loop was restructured once into a single straight-line sequence
  per iteration - reset the step context, run `BeforeStep` (skip the step's own action on failure),
  run the step (unless `BeforeStep` already failed), run `AfterStep` unconditionally, then break if
  anything failed - so `AfterStep` has exactly one call site regardless of which of the three
  sources failed, instead of duplicating "run `AfterStep`, then break" at each of the loop's
  existing failure exit points.
- Report entries still show the step's own text: a `BeforeStep` failure is recorded keyed by
  `step.Text` itself (`FailureMessage = "[BeforeStep] Type.Method: message"`), not a separate
  hook-only line with no step text. An `AfterStep` failure is a *second*, separate entry naming both
  the hook and the step it ran after (`StepText = "[AfterStep] Type.Method (after: step text)"`).
- No interaction with the built-in `Eventually` step: `Eventually` matches, resolves, invokes, and
  pumps its *inner* step entirely by itself inside its own retry loop, never going through
  `ScenarioRunner.Run`'s per-step loop. `BeforeStep`/`AfterStep` therefore fire once around the
  outer `"eventually X within N seconds"` step, never once per retry.
- The abandoned-scenario cleanup path (`Cleanup()`) is untouched - it has no notion of "mid-step",
  so `AfterStep` does not run for whatever step was in flight when a scenario is abandoned.

## Consequences

- Existing scenarios with no `[BeforeStep]`/`[AfterStep]` hooks are unaffected - the restructured
  loop's observable behavior (pass/fail, report entries) is unchanged when the new hook lists are
  empty.
- A `BeforeStep` failure skips the step's own action entirely; a team can no longer assume a step
  method always runs just because it matched.
- An `AfterStep` failure can turn an otherwise-passing scenario into a failure - it is not a
  side-channel incapable of affecting the result, matching `AfterScenario`'s existing precedent.
- `IStepContext` is mutated in place by `ScenarioRunner` and is safe to read only synchronously or
  from within the hook/step's own pumped `IEnumerator` - a reference stashed and read later from an
  event handler, a delayed callback, or a `Task` continuation may by then reflect a later step, with
  no way to tell. This must stay documented on the interface, not just here.
- `Eventually` is explicitly excluded from step-level hooks; wiring it in per retry attempt (should
  it turn out to matter in practice) is a separate, larger piece of scope for a future card.

## References

- `docs/superpowers/specs/2026-11-17-step-level-hooks-design.md`
- `docs/superpowers/plans/2026-11-18-step-level-hooks.md`
- Board card: `Pickle/boards/backlog/in-progress/add-before-step-and-after-step-hooks.md`
- `Editor/Execution/HookRegistry.cs`, `Editor/Execution/ScenarioRunner.cs` (`IStepContext`,
  `PickleStepContext`).
