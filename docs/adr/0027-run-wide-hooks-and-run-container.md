# 0027. BeforeTestRun/AfterTestRun hooks and a run-scoped DI tier

**Status:** Accepted
**Date:** 2026-11-25

## Context

Pickle had Before/After hooks scoped to a step (ADR 0016), a scenario, and a feature (ADR 0017),
but nothing scoped to the whole test run - there was no equivalent of Cucumber's `BeforeAll`/
`AfterAll` or Reqnroll's `[BeforeTestRun]`/`[AfterTestRun]` for one-time setup/teardown across an
entire suite execution.

NUnit's own `[SetUpFixture]` could be a workaround (it runs once per assembly/namespace around all
tests in scope), but it wouldn't give feature/scenario code access to whatever it sets up, and
doesn't fit Pickle's own hook/DI model (ADR 0005) the way the existing step/scenario/feature tiers
do.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Decision

A first-class run-scoped tier, answering the card's own open question ("does Pickle's hook/DI model
need a first-class run-scoped tier") in the affirmative, rather than leaving it to
`[SetUpFixture]`:

- `[BeforeTestRun]`/`[AfterTestRun]` (`Order` only - a run has no tags, so neither attribute has
  `Tags`/`Expression`), scanned the same way every other hook pair already is, into two more
  `HookEntry` lists (`Tags` always empty, so `Matches` is unconditionally true).
- `RunContainer` (`Editor/Discovery/RunContainer.cs`), the same shape as `FeatureContainer`
  (`Register<T>`/internal `TryResolve`, never auto-constructs). `FeatureContainer` gains an
  optional `RunContainer parent` constructor parameter, falling back to it in `TryResolve` exactly
  the way `ScenarioContainer` already falls back to its `FeatureContainer` parent (ADR 0017), one
  tier further up.
- `ScenarioRunner.CurrentRunContainer` (lazily created) and one paired `ScenarioContainer` live as
  new statics, built fresh at `RunBeforeTestRun()` and kept alive for the whole run - so a
  `[BeforeTestRun]` hook's own `Register<T>()` call is visible to `[AfterTestRun]` even with
  nothing put into `RunContainer`, and visible to every feature's `FeatureContainer` (and
  transitively every scenario) when it *is* registered there. `PickleFeatureRun.FeatureContainer`
  now builds `new FeatureContainer(ScenarioRunner.CurrentRunContainer)`.
- `ScenarioRunner.RunBeforeTestRun()`/`RunAfterTestRun()` walk every `HookRegistry` already built
  for a feature discovered in this run (`PickleFeatureRun.FeatureSuitesByFullName.Values.Select(r
  => r.Hooks).Distinct()` - test discovery runs before `RunStarted`, so every registry already
  exists by then), deduplicated by registry identity, and run each unique registry's
  `[BeforeTestRun]`/`[AfterTestRun]` hooks exactly once. Called from
  `PrettyReportCallbacks.Callbacks.RunStarted`/`RunFinished`.
- `RunStarted`/`RunFinished` are synchronous `void` callbacks with no live coroutine pump - a
  `[BeforeTestRun]`/`[AfterTestRun]` hook that returns `IEnumerator` is therefore **always** run
  bounded/synchronous (`CoroutineRunner.RunSynchronously`, via the same `RunBounded` helper the
  abandoned-scenario and forced-`AfterFeature` backstops already use), never given real frames -
  a permanent property of this tier, not an edge-case backstop.
- A failure (thrown, or a cut-short pump that never finished) cannot be attributed to any one NUnit
  test. Mirroring `RunAfterFeatureAndRecord`'s own precedent for exactly this situation: logged
  loudly (`Debug.LogError`/`Debug.LogException`) and recorded as a synthetic `PickleScenarioResult`
  (`ScenarioTestName = "[BeforeTestRun]"`/`"[AfterTestRun]"`) so it still shows up in
  `pickle-report.txt`.

## Consequences

- `PickleFeatureRun.For` caches one `HookRegistry` per test assembly (pre-existing, unrelated to
  this change) - "once per run" therefore really means **once per run, per participating test
  assembly's `HookRegistry`**, not a single global firing: a run touching two separate Pickle test
  assemblies (e.g. a project with Pickle features in both an EditMode and a PlayMode assembly)
  fires each assembly's own `[BeforeTestRun]`/`[AfterTestRun]` once each, not once overall.
  Cucumber/Reqnroll have no equivalent case to compare against (each scans exactly one glue/binding
  classpath per run).
- A `[BeforeTestRun]`/`[AfterTestRun]` hook that `yield return null`s expecting a real frame never
  gets one - always cut short at `CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS`, unlike
  `[BeforeFeature]`/`[AfterScenario]`'s normal (non-backstop) path.
- `RunStarted`/`RunFinished` fire for every Unity test run, including one with no Pickle feature at
  all - `RunBeforeTestRun`/`RunAfterTestRun` are then no-ops (nothing logged, nothing recorded).
- **`KnownHookRegistries()` reads `PickleFeatureRun.FeatureSuitesByFullName`, which test discovery
  populates for the whole, *unfiltered* loaded test tree** (the same fact `ComputeScheduledFeatureCounts`'s
  own doc already records about `RunStarted`'s `testsToRun`) - not only the scenarios this
  particular run's own `--filter`/category selection actually runs. A `[BeforeTestRun]`/
  `[AfterTestRun]` hook therefore fires whenever its assembly has **any** Pickle feature loaded for
  the current test mode (EditMode or PlayMode), even a run that filters down to one unrelated plain
  NUnit test, or one that `PickleTagFilter` has excluded every matching scenario from. Code-review
  finding, accepted as a known scope rather than redesigned into a lazy, per-actually-started-registry
  trigger (ADR 0017's `[BeforeFeature]`/`[AfterFeature]` needed exactly that kind of lazy,
  filter-correct triggering, at real design cost) - a project with an expensive `[BeforeTestRun]`
  hook (spinning up a server or browser) should expect it to run on every EditMode (or PlayMode) run
  touching that assembly, not only runs that exercise its own scenarios. Revisiting this as a lazy,
  first-scenario-triggered design (mirroring `[BeforeFeature]`) is tracked as a follow-up, not done
  here.
- `RunContainer` lives for exactly one Test Runner invocation (reset at the start of
  `RunBeforeTestRun`), never across two separate runs in the same Editor session - mirroring
  `FeatureContainer`'s own one-feature-file lifetime, one tier up.

## References

- `docs/superpowers/plans/2026-11-24-group-4-hook-system.md`
- `docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md`
- Board card: `Pickle/boards/backlog/done/add-beforetestrun-and-aftertestrun-hooks.md`
- `Editor/Execution/HookRegistry.cs` (`BeforeTestRunAttribute`/`AfterTestRunAttribute`,
  `RunBeforeTestRun`/`RunAfterTestRun`), `Editor/Discovery/RunContainer.cs`,
  `Editor/Discovery/FeatureContainer.cs` (`parent` fallback), `Editor/Execution/ScenarioRunner.cs`
  (`CurrentRunContainer`, `RunBeforeTestRun`/`RunAfterTestRun`),
  `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun.FeatureContainer`),
  `Editor/Reporting/PrettyReportCallbacks.cs` (`RunStarted`/`RunFinished`)
