# 0017. Feature-scoped hooks and a feature-level DI tier

**Status:** Accepted
**Date:** 2026-11-18

## Context

`ScenarioContainer` (`Editor/Discovery/ScenarioContainer.cs`) is deliberately scoped to one scenario
(ADR 0005): `PickleScenarioTestMethods.RunPickleScenario` builds a fresh, empty container for every
scenario, even for ten scenarios in the same `.feature` file. Nothing existed with a lifetime longer
than a scenario but shorter than the whole test assembly. A feature whose ten scenarios all need the
same slow scene load therefore re-ran that load in every scenario's `[BeforeScenario]` hook, since
there was no feature-lifetime place to cache it. Found while comparing Pickle against Reqnroll, whose
`FeatureContext` and `[BeforeFeature]`/`[AfterFeature]` solve the equivalent problem.

## Decision

Pickle gains the same capability - setup/teardown and shared state once per feature file - built to
fit how Pickle already does DI and hooks, not copied from Reqnroll's mechanism.

- `HookRegistry` (`Editor/Execution/HookRegistry.cs`) grows `[BeforeFeature]`/`[AfterFeature]`
  (`void` or `IEnumerator`), discovered by the same assembly scan that already finds the scenario and
  step hook attributes, and reusing the existing `HookEntry`, `Matches`/`NormalizeTags`, and
  `RunAndRethrow`/`RunHooks` machinery.
- Feature hooks are tag-scoped the same OR-over-a-tag-list way as the other hook pairs (ADR 0014),
  but matched against the feature's own tags (`PickleFeature.Tags`), not any one scenario's. A
  `[BeforeFeature("slow")]` hook runs when the feature file carries `@slow`, whichever scenario starts
  first.
- `FeatureContainer` (`Editor/Discovery/FeatureContainer.cs`) is a DI tier parallel to
  `ScenarioContainer`, living for one feature file. It is held as a lazily-built field on
  `PickleFeatureRun`, the same pattern `Registries` already uses, so it needs no new static cache.
  A `[BeforeFeature]` hook asks for it by constructor injection and `Register`s services into it.
- `FeatureContainer` never auto-constructs anything. It exposes only `Register<T>` and an internal
  `TryResolve`, so only what a feature hook explicitly registers is feature-scoped.
- `ScenarioContainer` takes an optional `FeatureContainer parent` constructor parameter. `Resolve`
  checks the parent before constructing a type fresh, and the container self-registers its parent the
  same way it self-registers itself. Whether a dependency is feature- or scenario-scoped is decided
  entirely by where it was registered, never by the consuming class, so step and hook constructors are
  unchanged. A transparent fallback was chosen over an explicit `FeatureContext`-style parameter that
  every step class would have to request and resolve from by hand.
- "First" and "last" scenario of a feature are tracked against a `ScheduledCount` that
  `PrettyReportCallbacks.RunStarted` computes from the test tree it is handed. **Correction (found in
  whole-branch review, after this ADR's original acceptance):** that tree is Unity's full, unfiltered
  loaded test tree, not the filtered subset `RunStarted` was originally assumed to receive -
  `ICallbacks.RunStarted`'s own XML doc says so, confirmed against
  `UnityEditor.TestTools.TestRunner.TestRunner.EditModeRunner.cs`. `ScheduledCount` is therefore only
  correct for a genuinely unfiltered run; under any real filter it is always the feature's unfiltered
  total, too high, and the `_finished >= ScheduledCount` check the normal path and abandoned-scenario
  `Cleanup()` both rely on never becomes true. `BeforeFeature`'s own timing is unaffected - it fires on
  a feature's first real `ScenarioRunner.Run` call regardless, which is already filter-correct by
  construction. A feature's scenarios are matched by test name, and placeholder tests (a parse failure
  or an outline that could not be expanded) are never counted.
- A second, filter-correct trigger for `AfterFeature` comes from `ICallbacks.TestStarted`/`TestFinished`,
  which (verified empirically against a real Editor run) fire for *suite*-level nodes too, bracketing
  exactly a suite's actually-selected children, exactly once, only when at least one child was
  selected - regardless of what filter was applied. `PrettyReportCallbacks.Callbacks.TestFinished` calls
  `ScenarioRunner.RunPendingAfterFeatures()` whenever the finishing node is a known feature suite. In the
  common unfiltered case this is a harmless no-op (the normal path already fired and unregistered the
  feature before its own scenario's `TestFinished`, let alone the suite's); under a filter it is what
  actually fires `AfterFeature`, promptly, instead of leaving it to the run-end backstop below.
- `AfterFeature` is guaranteed by three paths, depending on how the feature's scenarios finish:
  1. The normal end of `ScenarioRunner.Run`, when the last scheduled scenario finishes - the only path
     that can let a genuine multi-frame `IEnumerator` `AfterFeature` hook wait across real frames, and
     still the preferred path for an unfiltered run.
  2. The existing abandoned-scenario `Cleanup()` routine, when that last scenario is abandoned
     (e.g. a timeout).
  3. `RunPendingAfterFeatures`, a bounded/synchronous backstop called from two places: the suite-level
     `TestFinished` trigger above (the common case under any filter, firing promptly after the
     feature's own last selected scenario) and `PrettyReportCallbacks.RunFinished` (the final catch-all,
     for a feature still pending when the whole run ends - e.g. the run itself was stopped). A feature
     is tracked in `PendingAfterFeature` from its `BeforeFeature` until its `AfterFeature` runs, and is
     unregistered before the pump starts so a cut-short call can never be re-fired by the other call site.
  `RunPendingAfterFeatures`' own per-feature routine, `RunAfterFeatureAndRecord`, records a report entry
  only when there is something genuine to say (a hook failure, or a cut-short pump) - never a fake "ran
  fine, nothing to say" entry for a feature with no matching `AfterFeature` hook - and builds its
  `ScenarioContainer` through `PickleFeatureRun.BuildScenarioContainer()`, the same helper
  `RunPickleScenario` uses, so both paths always carry the same baseline `StepRegistry`/`IStepClock`
  registrations and can't drift apart.
- A `BeforeFeature` failure fails only the scenario that triggered it, with a `[BeforeFeature]
  Type.Method` report entry. Later scenarios in the feature proceed normally; any type the failed hook
  never registered falls back to ordinary per-scenario construction. A failing `AfterFeature` follows
  `AfterScenario`'s precedence: the first failure wins, and it becomes the closing scenario's failure.
- When no `ScheduledCount` was set (a direct `ScenarioRunner.Run` call outside a Test Runner
  invocation, as in `ScenarioRunnerTests`), every scenario counts as both first and last, so
  `BeforeFeature` and `AfterFeature` both fire around that one call.
- `[PickleDisabled]` works on feature hooks unchanged (ADR 0010), since `AssemblyScanning.DisabledReason`
  already applies to any method.

## Consequences

- Existing scenarios and features with no `[BeforeFeature]`/`[AfterFeature]` hooks are unaffected.
  `ScenarioContainer`'s new `parent` parameter and `Run`'s new `feature` parameter are both optional,
  and with no feature container the `Resolve` lookup behaves exactly as before.
- A feature-scoped dependency is shared across that feature's scenarios, so a step or hook that
  mutates a feature-registered service changes it for every later scenario in that file. Authors must
  treat feature-registered state as shared across scenarios, which is the point of the tier.
- `BeforeFeature` runs inside the first scenario that starts, so its time and any failure are charged
  to that scenario's result, not to a separate feature-level entry.
- Whenever `AfterFeature` is forced by `RunPendingAfterFeatures` (the suite-level `TestFinished` trigger
  or the run-end backstop) rather than by the normal in-`Run()` path, it is bounded and synchronous, so
  an `AfterFeature` hook that needs many frames is cut short at that point - the same limit the
  abandoned-scenario cleanup already has. Under any real filter this is now the *common* case, not a
  rare one, so a multi-frame `AfterFeature` hook should not assume it always gets to wait across frames.
- A forced `AfterFeature` failure (or cut-short pump) cannot retroactively fail a test the way the normal
  path's failure can: on the normal path, an `AfterFeature` failure becomes the closing scenario's own
  NUnit result (red in the Test Runner); on the backstop path, that scenario's own test has already
  finished (green) by the time the backstop runs, so a hook failure there can only ever reach the
  synthetic `[AfterFeature, forced]` entry in `pickle-report.txt`. `RunAfterFeatureAndRecord` therefore
  also logs each such failure (and a cut-short pump) to the console via `Debug.LogError`/
  `Debug.LogException`, so it is visible without a developer having to go looking in that report file.
- A feature's `ScheduledCount` is correct only for a genuinely unfiltered run (see the corrected bullet
  above); under a filter it stays wrong, and relying on it alone would mean `AfterFeature` never fires
  until the whole run ends. The suite-level `TestFinished` trigger exists specifically to cover that
  gap, filter-correctly, with no counting involved. Code that drives `ScenarioRunner.Run` outside the
  Test Runner (no `RunStarted`/`TestFinished` ever fire) still gets the every-scenario-is-first-and-last
  fallback, correct for a single scenario but not for a real multi-scenario feature run driven this way.
- No cross-feature sharing: a `FeatureContainer` lives for exactly one feature file. Exposing feature
  metadata (name, tags) as injectable data is out of scope and would be a separate change.

## References

- `docs/superpowers/specs/2026-11-18-feature-scoped-hooks-design.md`
- Board card: `Pickle/boards/backlog/in-progress/feature-scoped-hooks-and-dependency-injection-tier.md`
- `Editor/Execution/HookRegistry.cs` (`BeforeFeatureAttribute`/`AfterFeatureAttribute`,
  `RunBeforeFeature`/`RunAfterFeature`), `Editor/Discovery/FeatureContainer.cs`,
  `Editor/Discovery/ScenarioContainer.cs` (`parent` fallback in `Resolve`),
  `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun`'s `FeatureContainer`, `ScheduledCount`,
  `BuildScenarioContainer`, and `RunPickleScenario`), `Editor/Execution/ScenarioRunner.cs` (`Run`'s
  `feature` parameter, `RunPendingAfterFeatures`, `RunAfterFeatureAndRecord`),
  `Editor/Reporting/PrettyReportCallbacks.cs` (`RunStarted`, `Callbacks.TestFinished`, `RunFinished`).
