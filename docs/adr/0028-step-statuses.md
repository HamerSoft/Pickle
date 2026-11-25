# 0028. Step statuses

**Status:** Accepted
**Date:** 2026-11-25

## Context

`PickleStepResult` only ever carried a `Passed` bool - every step was either `true` or `false`,
with no way to say a step was never run because an earlier step in the same scenario failed, or
that a step failed only because no step definition matched its text. Cucumber/Reqnroll both
distinguish `passed`/`failed`/`skipped`/`undefined` (and `pending`, which the reporter explicitly
chose not to add here - see the design doc's Non-goals).

Two concrete gaps followed from the bool-only model:

- A step after a failing step in the same scenario was silently absent from `stepResults`
  entirely - `ScenarioRunner.Run`'s per-step `foreach` loop `break`s on the first failure, so
  nothing ever added an entry for the steps that never got a chance to run. A report reader saw
  three steps in the feature file and one recorded result, with no indication the other two were
  skipped rather than, say, not parsed.
- An unmatched step (`PickleMissingStepException`) was recorded identically to a step whose own
  code threw - both just `Passed = false`, indistinguishable in the report.

Found during the same Cucumber/Reqnroll gap analysis (2026-11-24) that produced group-4; tracked
as board card `report-pending-skipped-and-undefined-step-statuses`, foundational to two other
group-5 cards (dry-run mode, new report formats) that both need richer-than-pass/fail statuses to
render anything meaningful.

## Decision

- A new `PickleStepStatus` enum (`Passed`, `Failed`, `Skipped`, `Undefined`) on
  `PickleStepResult`, additive alongside the existing `Passed` bool rather than replacing it:
  `Passed` becomes a derived property (`Status == PickleStepStatus.Passed`), so every existing
  consumer (the ✔/✘ symbol logic in `PrettyReportWriter`, `PickleScenarioResult.Passed`) is
  untouched. Every existing `new PickleStepResult(text, bool, message)` call site (sixteen, all
  synthetic hook-failure/abandoned-scenario entries) migrated to pass `PickleStepStatus.Failed`
  literally - a mechanical swap, since none of them ever passed `true` by construction.
- At the real per-step call site in `ScenarioRunner.Run`, the status is computed from the
  exception type, not just whether one was thrown:
  ```csharp
  var status = stepOutcomeFailure == null ? PickleStepStatus.Passed
      : stepOutcomeFailure is PickleMissingStepException ? PickleStepStatus.Undefined
      : PickleStepStatus.Failed;
  ```
  `PickleAmbiguousStepException`/`PickleDisabledStepException`/`PickleInvalidStepDefinitionException`
  all fall through to `Failed`, unchanged from today - the card's own framing was "unbound step",
  not Cucumber's broader status vocabulary, and distinguishing those as their own status was
  called out as a non-goal.
- The step loop (`ScenarioRunner.Run`) changed from `foreach (var step in scenarioCase.Steps)` to
  an indexed `for` loop over `scenarioCase.Steps[stepIndex]`, with `stepIndex` declared outside
  the loop so it is still in scope once the loop exits (by `break` or by finishing normally).
  Immediately after that loop's closing brace, every step the `break` left un-run is recorded:
  ```csharp
  for (var remaining = stepIndex + 1; failure != null && remaining < scenarioCase.Steps.Count; remaining++)
  {
      stepResults.Add(new PickleStepResult(scenarioCase.Steps[remaining].Text, PickleStepStatus.Skipped, null));
  }
  ```
  Placed after the loop (not inside it) so it runs exactly once, after `stepIndex` and `failure`
  have their final values - inside the loop it would double-count or mis-order. Guarded by
  `failure != null` so a scenario where every step passes adds nothing (the loop exits with
  `remaining = stepIndex + 1 = scenarioCase.Steps.Count`, never satisfying `remaining < Count`,
  independently of the guard).

## Consequences

- A report reader now sees every step the feature file declares, in order, for a failing
  scenario - a `Failed` entry for the one that actually broke, then a `Skipped` entry (no
  `FailureMessage`) for each step after it that never got a chance to run. Its own method is
  guaranteed to never have executed.
- `Run_WhenANestedCoroutineInAStepThrows_RecordsTheRealFailure_AndRunsThisScenariosAfterHooks`
  (pre-existing, group-4) needed updating: its scenario has a second step after the one that
  throws, and its assertion of `recorded.Steps.Count == 1` was itself an assertion of the bug this
  ADR fixes. It now asserts two entries - the original `Failed` one, plus the second step's new
  `Skipped` entry - rather than being exempted from the behavior change.
- `Undefined` is a strictly narrower signal than `Failed`: only `PickleMissingStepException`
  qualifies, so a dry-run pass or a future report format can tell "nobody wrote this step" apart
  from "the step broke" without re-parsing `FailureMessage` text.
- Both are purely additive to `pickle-report.txt`/future report formats (ADR 0003: still one
  NUnit `TestMethod` per scenario, not per step) - Unity's own Test Runner window keeps showing
  the scenario's existing single pass/fail result, unaffected by either change.

## References

- `docs/superpowers/plans/2026-11-25-group-5-reporting-and-execution-visibility.md`
- `docs/superpowers/specs/2026-11-25-group-5-reporting-and-execution-visibility-design.md`
- Board card: `Pickle/boards/backlog/todo/report-pending-skipped-and-undefined-step-statuses.md`
- `Editor/Reporting/PickleStepResult.cs` (`PickleStepStatus`, `PickleStepResult.Passed`),
  `Editor/Execution/ScenarioRunner.cs` (the per-step status computation, the indexed step loop and
  its post-loop `Skipped` recording)
