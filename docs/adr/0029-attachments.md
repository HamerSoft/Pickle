# 0029. Attachments

**Status:** Accepted
**Date:** 2026-11-25

## Context

Cucumber/Reqnroll both let a step or hook attach arbitrary evidence (most commonly a screenshot
on failure) to the running test, surfaced later in the report. Pickle had no equivalent: a step
or hook that wanted to capture a screenshot on failure had nowhere to put it other than a log
line, with no structured link back to the step or scenario that produced it.

A throwaway spike (recorded in the design doc) found that NUnit's own `TestContext.AddTestAttachment`
does not exist anywhere in Unity's bundled NUnit fork, on either editor (2022.3.16f1/Mono,
7000.0.0a12/CoreCLR) - confirmed by a compile error and a `strings` search of both
`nunit.framework.dll` binaries turning up zero "attachment" references. This card is therefore
new attachment infrastructure, not the thin wrapper it hoped to be.

Found during the same Cucumber/Reqnroll gap analysis (2026-11-24) that produced group-4; tracked
as board card `support-attachments-in-failure-reports`, which declares `depends-on
expose-scenario-context-to-hooks` (already shipped in group-4 as `IScenarioContext`).

This task built on two pieces already in place from earlier in this same plan:
`PickleStepStatus`/the indexed step loop (ADR 0028), and `PickleAttachment`/`AttachmentStore`
(Task 4, no ADR of its own - folded into this one, the first attachment-facing ADR).

## Decision

- `IStepContext`/`IScenarioContext` each gain two `Attach` overloads:
  ```csharp
  void Attach(byte[] data, string mediaType, string name = null);
  void Attach(string filePath, string name = null);
  ```
  A step's own `Attach` call (including from a `[BeforeStep]`/`[AfterStep]` hook, which shares
  the step's own `IStepContext` instance per ADR 0016) lands on that step's own
  `PickleStepResult.Attachments`. An `[AfterScenario]`/`[BeforeScenario]` hook's `Attach` call
  (via `IScenarioContext`) lands on the whole scenario's `PickleScenarioResult.Attachments`
  instead - there is no "current step" to attach to from that tier, and the card's own
  motivating case (capture a screenshot only when `IScenarioContext.Passed == false`) is itself
  scenario-scoped, not step-scoped.
- Attachments are written to disk immediately, inside `Attach()` itself, via `AttachmentStore`
  (Task 4) - not buffered in memory for the run. A scenario test's attachment is on disk by the
  time its own `Attach()` call returns, so a run that crashes immediately afterwards still leaves
  it behind.
- `PickleStepContext` gains a `List<PickleAttachment> Attachments` that resets to a new empty
  list at the exact point `Step`/`Passed`/`Failure` are already reset, each step - but a private
  `_attachmentCount` field that is **never** reset, because one `PickleStepContext` instance is
  reused across every step in the scenario. Getting this backwards (resetting the counter instead
  of only the list) would make two attachments from two different steps in the same scenario
  collide on the same file name, silently overwriting one with the other. `PickleScenarioContext`
  gets the mirror-image simpler case: its own `Attachments` list and counter are never reset,
  since one `PickleScenarioContext` instance is created per scenario and never reused.
- Both contexts pass a different `scope` string to `AttachmentStore` (`"step"` vs. `"scenario"`),
  which `AttachmentStore` folds into the file name (`<index:000>-<scope>-<name>.<ext>`). This is
  the fix for a real collision: a step and an `[AfterScenario]` hook in the same scenario that
  both attach with no name and the same media type would otherwise both resolve to index `000`
  and the same default "attachment" name, landing on the very same path and one silently clobbering
  the other on disk. The scope prefix keeps their file names, and therefore their files, distinct
  even when every other naming input matches.
- `PickleStepResult` gains a fourth, optional constructor parameter,
  `IReadOnlyList<PickleAttachment> attachments = null`, defaulting to `Array.Empty<PickleAttachment>()`
  - every existing three-argument call site (sixteen, all synthetic hook-failure/abandoned-scenario
  entries) is untouched. Only the one real per-step call site in `ScenarioRunner.Run` passes
  `stepContext.Attachments` through. `PickleScenarioResult` gains a new settable
  `List<PickleAttachment> Attachments { get; set; } = new()`, read from `scenarioContext.Attachments`
  at both of `Run`'s `Record()` and `RunAfterFeatureAndRecord`'s own `PickleScenarioResult`
  construction. `RunAfterFeatureAndRecord`'s inline `new PickleScenarioContext(...)` was lifted
  into a local variable so its closing block could read its `Attachments` back out.
  `RunLevelHookAndRecord` (`[BeforeTestRun]`/`[AfterTestRun]`) is untouched - there is no
  `IScenarioContext` at that tier, so its `PickleScenarioResult.Attachments` stays the default
  empty list.

## Consequences

- A step or hook can now capture and attach evidence (most obviously a screenshot on failure via
  `IScenarioContext.Passed == false`) and have it show up, as a resolved path on disk, against
  the exact step or scenario that produced it - the foundation a future HTML/Cucumber Messages
  report format (the sibling `add-html-and-cucumber-messages-report-formats` card) needs to embed
  or reference it.
- Write-immediately means an attachment survives a crash that happens after it was written, at
  the cost of writing files for scenarios whose report entry may never actually be read (e.g. a
  passing scenario's own hook attachment, if nothing else about that scenario is ever recorded).
  Considered and rejected in favor of in-memory buffering (see design doc's Non-goals) - buffering
  across a whole run risks unbounded memory growth with no corresponding win, since
  `AttachmentStore`'s naming scheme already makes collisions a non-issue once scope is in the key.
- `PickleStepContext`'s attachment counter living for the whole scenario (not reset per step) is
  the one subtle invariant this task turned into an explicit test
  (`Attach_IsClearedBetweenSteps_ButTheFileCounterIsNot`) specifically so a future refactor that
  moves the reset point can't silently reintroduce the collision this ADR's scope-prefix fix
  already covers for the step/scenario case, but would not cover for two steps colliding with
  each other.

## References

- `docs/superpowers/plans/2026-11-25-group-5-reporting-and-execution-visibility.md`
- `docs/superpowers/specs/2026-11-25-group-5-reporting-and-execution-visibility-design.md`
- Board card: `Pickle/boards/backlog/done/support-attachments-in-failure-reports.md`
- `Editor/Reporting/PickleAttachment.cs`, `Editor/Reporting/AttachmentStore.cs` (Task 4)
- `Editor/Execution/ScenarioRunner.cs` (`IStepContext.Attach`/`IScenarioContext.Attach`,
  `PickleStepContext`/`PickleScenarioContext`), `Editor/Reporting/PickleStepResult.cs`,
  `Editor/Reporting/PickleScenarioResult.cs`
