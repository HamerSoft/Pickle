---
title: Feature-scoped hooks and a feature-level dependency injection tier
date: 2026-11-18
reporter: Ruben Hamers
status: design
---

# Feature-scoped hooks and a feature-level dependency injection tier

## Intent and why

From `Pickle/boards/backlog/in-progress/feature-scoped-hooks-and-dependency-injection-tier.md`:
`ScenarioContainer` (`Editor/Discovery/ScenarioContainer.cs`) is deliberately scoped to one scenario
(ADR 0005) - a fresh, empty instance every time, even for ten scenarios in the same `.feature` file.
There is no tier longer-lived than a scenario but shorter-lived than the whole test assembly.
Concrete motivating case: a feature with ten scenarios that all need the same slow scene load re-runs
that load in every scenario's `[BeforeScenario]` hook today, since nothing exists to cache it in
across scenarios of the same feature.

Reqnroll's `FeatureContext` + `[BeforeFeature]`/`[AfterFeature]` solve the equivalent problem there.
This gives Pickle the same *capability* - setup/teardown and shared state once per feature file - but
built to fit how Pickle already does DI and hooks (constructor injection, no method parameters, no
magic context object), not copied wholesale from Reqnroll's own mechanism.

## Goals

- New `[BeforeFeature]`/`[AfterFeature]` hook attributes, discovered by the same assembly-scanning
  `HookRegistry` already does, running once per feature file: `BeforeFeature` before the first scenario
  of that feature to actually run in this test execution, `AfterFeature` after the last.
- A new `FeatureContainer`, parallel to `ScenarioContainer`, living for the whole feature. A
  `[BeforeFeature]` hook can ask for it by constructor injection and `Register` services into it, the
  same way `ScenarioContainer.Register` already seeds instances.
- Transparent resolution: `ScenarioContainer.Resolve(type)` checks the feature container before
  constructing a fresh instance, so an ordinary step/hook class's constructor is completely unchanged -
  whether a dependency is feature- or scenario-scoped is decided entirely by where it was registered,
  never by anything the consuming class writes.
- Correct under test filtering (tag/category or individual-test selection in the Unity Test Runner or
  CI): a feature run as a filtered subset of its scenarios still gets exactly one `BeforeFeature`
  (before the first of that subset to run) and one `AfterFeature` (after the last of that subset to
  run) - never zero, never more than one, regardless of which subset was selected or what order
  NUnit/Unity runs them in.
- `[BeforeFeature]`/`[AfterFeature]` may return `void` or `IEnumerator`, same as every other Pickle
  hook, pumped through the same `CoroutineRunner`.
- Tag-scoped the same OR-over-a-tag-list way the other hook pairs already are (ADR 0014), matched
  against the feature's own tags (`PickleFeature.Tags`), not any one scenario's tags - a
  `[BeforeFeature("slow")]` hook runs if the feature file itself carries `@slow`, independent of which
  scenario happens to start or finish first.
- `AfterFeature` always runs once `BeforeFeature` has run, even if a scenario mid-feature throws, is
  abandoned (e.g. a timeout), `BeforeFeature` itself failed, or the whole run is stopped before every
  scheduled scenario gets a chance to start - mirroring the guarantee `AfterScenario` already has for
  one in-flight scenario, generalized to possibly-several in-flight features.
- `[PickleDisabled]` keeps working on `[BeforeFeature]`/`[AfterFeature]` methods for free
  (`AssemblyScanning.DisabledReason` already works on any method - ADR 0010); stated as a goal so it
  isn't accidentally dropped, not because it needs new work.

## Non-goals

- No change to `ScenarioContainer`'s public API shape beyond the new fallback lookup - `Register`/
  `Resolve` keep their existing signatures and behavior when there is no feature container.
- No per-step or per-scenario override of feature-hook tag scoping - only `PickleFeature.Tags` is
  consulted.
- No explicit `FeatureContext`-style object a step method must ask for to read feature *metadata*
  (name, tags, etc.). `FeatureContainer` is a DI container for services, like `ScenarioContainer`, not
  a metadata-carrying context object - if feature name/tags-as-injectable-data turns out to be wanted
  later, that is a separate, smaller card.
- No cross-feature sharing. A `FeatureContainer` lives for exactly one feature file, never shared
  across features, matching the existing per-feature lifetime of `PickleFeatureRun`.
- No change to `[BeforeScenario]`/`[AfterScenario]`/`[BeforeStep]`/`[AfterStep]` behavior or signatures.

## Approaches considered

**Resolution model** (confirmed with Ruben before writing this doc):
1. *Explicit `FeatureContext`-style parameter a step/hook class must ask for and pull dependencies from
   by hand.* Rejected - every other injected Pickle type (`IStepClock`, `IStepContext`, the registries)
   resolves via plain constructor injection; this would be the only type requiring a second, manual
   resolution step, and Pickle already rejected the "explicit object instead of injection" shape for
   `IStepContext` (ADR/step-hooks design: "never a method parameter").
2. **Transparent fallback - chosen.** `ScenarioContainer.Resolve` asks the feature container before
   building fresh. A step class's constructor looks exactly like it does today; only where a type was
   `Register`ed decides its scope.

**Lifetime/identity of the feature container:**
1. *A second static cache tier, keyed by feature, parallel to `PickleFeatureRun.Cache`.* Rejected -
   unnecessary. `GherkinSuiteAttribute.BuildFeatureSuite` already constructs exactly one
   `PickleFeatureRun` per feature file and closes over that same instance for every scenario test built
   for that suite (`Editor/Execution/GherkinSuiteAttribute.cs:75`, `var run = new
   PickleFeatureRun(...)`, passed into every `BuildScenarioTest` call for that feature). A lazily-built
   `FeatureContainer` field directly on `PickleFeatureRun` needs no new cache, no new key, and -
   critically - is never part of the static per-assembly `Cache` dictionary, so none of ADR 0001's
   domain-reload/CoreCLR concerns about that dictionary apply to it; `PickleFeatureRun` instances
   themselves are rebuilt fresh every time `BuildFrom` runs (suite-build time), same as today.
2. **`FeatureContainer` as a lazy field on `PickleFeatureRun` itself - chosen.** Same pattern already
   used for `Registries` (`PickleFeatureRun.cs:239`, built on first access, cached on the instance).

**Ordering - when `BeforeFeature`/`AfterFeature` actually fire:**
1. *Hook into NUnit's own `TestFixture` `OneTimeSetUp`/`OneTimeTearDown` semantics* (each `.feature`
   file already becomes its own `TestFixture` - `GherkinSuiteAttribute.CreateSuite` - which is exactly
   the once-per-fixture, filter-correct lifecycle NUnit gives for free). Rejected for now: every
   `TestFixture` built this way shares the same empty marker `Type` with no attributed `OneTime*`
   methods on it, so wiring to NUnit's own lifecycle would mean overriding `TestSuite.MakeTestCommand`
   or wrapping a `DelegatingTestCommand` around the dynamically-built suite - deep NUnit-internals
   territory with no existing precedent in this codebase (`NUnitTestCaseBuilder`/`MethodWrapper` go
   deep into *building* tests, never into customizing how a suite's own setup/teardown runs). Worth
   revisiting only if the counting approach below proves fragile in practice.
2. *A static total-scenario-count per feature (known at suite-build time), compared against a running
   "finished" counter.* Rejected alone - breaks under test filtering: a filtered-out scenario never
   "finishes," so the total is never reached and `AfterFeature` never fires.
3. **Use `PrettyReportCallbacks.Callbacks.RunStarted(ITestAdaptor testsToRun)` - currently a no-op - to
   learn the live, already-filtered test tree at the start of each run, and from it compute, per
   feature, exactly how many of its scenario tests are scheduled for *this* run - chosen.**
   `PickleFeatureRun` stores that count; `RunPickleScenario`/`ScenarioRunner.Run` increment
   started/finished counters against it, mirroring the existing pending-cleanup pattern already used
   for the abandoned-scenario case.

**`BeforeFeature`-failure propagation:**
1. *Fail every remaining scenario in the feature immediately once `BeforeFeature` has failed* (treat it
   as a feature-wide abort). Rejected - needs new cross-scenario failure-propagation machinery (a static
   "this feature's setup failed" flag every later scenario must check) for a case transparent-fallback
   DI already degrades gracefully from on its own.
2. **Only the triggering scenario fails, with the hook's own error; every later scenario in the feature
   proceeds normally - chosen.** Any type the failed hook never got to register simply falls back to
   ordinary per-scenario construction, behaviorally identical to there being no `[BeforeFeature]` hook
   for that one dependency.

## Decisions

### `FeatureContainer`

```csharp
public class FeatureContainer
{
    private readonly Dictionary<Type, object> _instances = new();

    public void Register<T>(T instance) => _instances[typeof(T)] = instance;

    // Returns only what was explicitly registered - never constructs. A type nobody registered
    // into the feature container is not a feature-scoped dependency; it falls through to the
    // caller's own (scenario-scoped) construction instead.
    internal bool TryResolve(Type type, out object instance) => _instances.TryGetValue(type, out instance);
}
```

It must never auto-construct and cache a type just because some scenario asked for it unregistered -
otherwise the first scenario to ask for an ordinary, unregistered type would accidentally make every
later scenario share that same instance, silently reintroducing the cross-scenario state leak ADR 0005
exists to prevent.

Lives as a lazily-built field on `PickleFeatureRun`, next to the existing lazy `Registries` property -
same pattern. It needs its own simple lazy-init, not the static `CacheLock`: that lock guards the
static, cross-feature `Cache` dictionary, while each `PickleFeatureRun`'s `FeatureContainer` belongs to
one instance and is never shared across features or assemblies.

### `ScenarioContainer` grows a parent fallback

```csharp
public ScenarioContainer(FeatureContainer parent = null) { ... }

object Resolve(Type type, List<Type> chain)
{
    if (_instances.TryGetValue(type, out var cached))
        return cached;                                    // 1. this scenario's own, unchanged

    if (parent != null && parent.TryResolve(type, out var fromFeature))
        return fromFeature;                                // 2. feature-registered, never cached here

    // 3. construct fresh exactly as today, cached only in this scenario's own _instances
    ...
}
```

Additive and backward-compatible: with no `FeatureContainer` passed (every existing call site, and
`ScenarioContainerTests` constructing one directly), `Resolve` behaves exactly as it does today.

### Wiring through `RunPickleScenario`/`ScenarioRunner.Run`

`PickleScenarioTestMethods.RunPickleScenario` passes `feature.FeatureContainer` into the new
`ScenarioContainer(parent)` constructor. `ScenarioRunner.Run` takes on the responsibility of running
`BeforeFeature` (before this scenario's own `BeforeScenario`) when this is the feature's first
scheduled scenario to start, and `AfterFeature` (after this scenario's own `AfterScenario`) when this is
the feature's last scheduled scenario to finish - reusing `HookRegistry`'s existing pumped-coroutine
hook-running machinery against two new `_beforeFeature`/`_afterFeature` `HookEntry` lists, matched
against `PickleFeature.Tags` instead of `scenarioCase.Tags`.

### Scheduling: who is "first" and who is "last"

**Counting only real scenario tests.** `BuildFeatureSuite` already knows, at suite-build time, exactly
which `TestMethod`s are real scenario tests for a feature (every one added via `BuildScenarioTest`) as
opposed to a parse-error/invalid-outline placeholder (added via `BuildFailingTest`, backed by
`FailWithParseError`, which never touches `ScenarioRunner.Run` or any counter). `BuildFeatureSuite`
records each real scenario test's `FullName` directly onto the `PickleFeatureRun` it already builds for
that feature (a `HashSet<string> ScenarioTestNames`), and `BuildFrom` also rebuilds a static
`Dictionary<string, PickleFeatureRun>` from those names (overwritten in full on every `BuildFrom` call,
the same "rebuilt fresh at suite-build time" lifetime `PickleFeatureRun.Cache` already has - no
domain-reload concern beyond what ADR 0001 already covers there). A placeholder test is therefore never
counted as "scheduled," so a malformed outline sitting alongside otherwise-valid scenarios in the same
feature can never make `AfterFeature` silently fail to fire.

**Computing the scheduled count without assuming instance reuse.** `RunStarted(ITestAdaptor
testsToRun)` walks the already-filtered tree once per run, and for every leaf test whose `FullName` is
a key in that lookup, resolves the owning `PickleFeatureRun` and increments a per-feature count.
`RunStarted` always **sets** (never assumes-and-increments) that `PickleFeatureRun`'s `ScheduledCount`
and explicitly resets its `started`/`finished` counters to `0` - this does not rely on "NUnit/Unity
always rebuilds the suite tree fresh before every run" as a guarantee; whether or not the same
`PickleFeatureRun` instance happens to survive across two runs, `RunStarted` always starts it clean for
the run that is actually about to happen.

**Firing the hooks.** `RunPickleScenario` increments `started` and triggers `BeforeFeature` when it is
the first; `ScenarioRunner.Run`'s existing `finally` block increments `finished` and triggers
`AfterFeature` when `finished` reaches `ScheduledCount`.

**Guaranteeing `AfterFeature` fires even if the run never gets there.** The existing
`_pendingCleanup`/`_pendingOwner` slot only ever tracks one in-flight *scenario* (the one that might be
abandoned without being disposed) - it has no notion of "the run stopped before the next scenario of
this feature even started," which is a different situation (nothing was abandoned; the remaining
scenarios simply never ran). To cover that, add a second, small static set,
`_featuresPendingAfterFeature` (keyed by the `PickleFeatureRun` instance): a feature is added to it the
moment its `BeforeFeature` runs and removed the moment its `AfterFeature` runs (whether triggered by
reaching `ScheduledCount` normally, or by the forced path below). `PrettyReportCallbacks.RunFinished`
(which already calls `ScenarioRunner.RunPendingCleanup()` for the single-scenario case) also forces
`AfterFeature` - bounded/synchronous, via the same `RunBounded`/`CoroutineRunner.RunSynchronously` path
already used for scenario cleanup - for every feature still in that set. This makes "the run ends" the
one unconditional backstop for `AfterFeature`, regardless of *why* the feature's remaining scenarios
never finished (filtered out, run stopped, or a plain abandoned-scenario timeout that happened to be
the feature's last one, which keeps working exactly as already designed above).

Outside a real Test Runner invocation (e.g. `ScenarioRunnerTests` calling `ScenarioRunner.Run` directly
against one scenario, bypassing `GherkinSuiteAttribute`/`RunStarted` entirely), no `ScheduledCount` is
ever set for that `PickleFeatureRun` (it defaults to `0`/unset). Fallback: an unset `ScheduledCount`
means "treat every scenario as both first and last" - `BeforeFeature` and `AfterFeature` both fire
around that single call. This keeps today's direct-`ScenarioRunner.Run` unit tests working unchanged.

### Addendum (post-implementation correction): `RunStarted` is NOT filtered

**This correction supersedes the "Computing the scheduled count" paragraph above where the two
disagree; the rest of this section stands.** Implementing and whole-branch-reviewing the above
surfaced a false premise: `ICallbacks.RunStarted(ITestAdaptor testsToRun)`'s own XML doc says
`testsToRun` is "the full loaded test tree," confirmed by reading
`UnityEditor.TestTools.TestRunner.TestRunner.EditModeRunner.cs` directly - it invokes the event with
`m_Runner.LoadedTest` (the whole assembly's tree) *before* the run's actual filter is ever applied a
few lines later. `RunStarted` therefore cannot compute a filter-correct `ScheduledCount`: under any
real filter (an NUnit category/tag filter, "Run Selected" on one scenario in the Test Runner window,
re-running only failed tests), `ScheduledCount` is always the feature's unfiltered total, `finished`
never reaches it, and `AfterFeature` always falls through to the run-end backstop - late (after every
other feature in the run has already finished, not promptly after its own feature), and only ever
bounded/synchronous (no real multi-frame wait possible there), for the single most common filtered
workflow a developer actually uses.

**One existing piece turns out to already be correct and needs no change: `BeforeFeature`'s own
timing.** `MarkScenarioStarted`'s `_started == 1` condition only becomes true on the first *real*
`ScenarioRunner.Run` call for a feature in this execution - and `Run` is only ever invoked for
scenarios NUnit actually decided to run. That is already filter-correct by construction, with no
counting involved; nothing about `BeforeFeature`'s firing needs to change.

**The fix: a second, earlier, per-feature trigger for the already-built backstop, using a different,
genuinely-filtered signal.** `ICallbacks.TestStarted(ITestAdaptor test)`/`TestFinished(ITestResultAdaptor
result)` - unlike `RunStarted` - fire reactively as Unity's runner actually visits nodes, and (verified
empirically against a real Editor run, in all three cases: no filter, filtered to one of several
children, and filtered to exclude the whole suite) they fire for *suite*-level nodes too, not just leaf
tests: a suite's own `TestStarted`/`TestFinished` brackets exactly its *actually selected* children,
firing exactly once per run, only when at least one child was selected. This holds regardless of
whether the suite was built by normal reflection-based discovery or, as `GherkinSuiteAttribute.CreateSuite`
does, by hand - the mechanism doesn't care how a node got into the executed tree, only that it's a real
node in it.

`PrettyReportCallbacks.Callbacks.TestFinished` therefore gains one more check, alongside its existing
`RunPendingCleanupFor` call: if `result.Test.IsSuite` and `result.Test.FullName` is a key in
`PickleFeatureRun.FeatureSuitesByFullName`, call `ScenarioRunner.RunPendingAfterFeatures()` - the exact
same method the run-end backstop already calls from `RunFinished`, unchanged. No other file needs to
change:
- In the common, unfiltered case, the normal in-`Run()` path (ADR'd above) already fires `AfterFeature`
  and unregisters the feature from the pending set *before* the scenario's own `TestFinished` can even
  fire, let alone the enclosing suite's - so this new call is a harmless, already-proven no-op there
  (nothing pending, nothing happens), confirmed by the unregister-before-pump ordering `RunAfterFeatureAndRecord`'s hardening already has.
- In a filtered run, the feature is already correctly sitting in `PendingAfterFeature` (via
  `BeforeFeature`'s already-correct, filter-blind-free registration above) when the suite's real last
  selected child finishes; this new trigger catches it immediately, instead of waiting for the entire
  run to end.

This is not a replacement for the `ScheduledCount`/normal-path mechanism, which stays exactly as
designed above and remains the *preferred* path - it is the only one that can let a genuine multi-frame
`IEnumerator` `AfterFeature` hook (e.g. an async scene unload) wait across real frames, because it runs
inside the scenario's own pumped coroutine. The new suite-level trigger is a second, earlier-firing,
bounded/synchronous backstop for exactly the case the first one's filter-blindness misses - the same
bounded/cut-short tradeoff already accepted for the abandoned-scenario case, not a new one.

**This also means the run-end backstop (`RunAfterFeatureAndRecord`, already merged) now fires far more
often than originally assumed** - every filtered run, promptly, rather than as a rare whole-run-stopped
edge case - so two issues that were tolerable as rare-edge-case gaps become load-bearing and must be
fixed as part of this same correction:
- **No fake report entries when nothing happened.** `RunAfterFeatureAndRecord` must record a result only
  when there is a genuine failure to report or the pump was cut short - never an empty "ran fine, nothing
  to say" entry for a feature with no matching `[AfterFeature]` hook at all. (Whether to also skip
  *registering* a feature as pending in the first place when no hook could ever match its tags is left to
  the builder; recording nothing when nothing happened is the part that must hold.)
- **The backstop's container must carry the same baseline registrations the normal path's does.**
  `RunAfterFeatureAndRecord` currently builds its `ScenarioContainer` with only `feature.FeatureContainer`
  as parent - missing `StepRegistry`, `IStepClock`, and `IStepContext`, which `RunPickleScenario`/`Run`
  always register on the normal path. An `[AfterFeature]` hook class injecting `IStepClock` (e.g. to
  measure how long cleanup took) or `IStepContext` works on the normal path and fails to resolve on this
  one - and because this path is now common, not rare, that failure would be common too. Build the
  backstop's container with the same baseline registrations `RunPickleScenario` uses, ideally through one
  shared helper both call, so the two containers can never drift apart again.

### Failure recording

`BeforeFeature` failure: recorded into the triggering scenario's own step results with a new
`[BeforeFeature] Type.Method` prefix (mirroring `BEFORE_HOOK_PREFIX`) and becomes that scenario's
failure - it runs before that scenario's own `BeforeScenario`, so a `BeforeFeature` failure means
`BeforeScenario`/the scenario's steps never run either, one level earlier than today's
`BeforeScenario`-fails-stops-everything rule.
`AfterFeature` failure: recorded into the closing scenario's own result with an `[AfterFeature]
Type.Method` prefix, following `AfterScenario`'s existing precedence (first failure wins; an
`AfterFeature` failure on an otherwise-passing scenario becomes *that* scenario's failure, exactly as an
`AfterScenario` failure does today) - but only on the normal in-`Run()` path, where `AfterFeature` runs
inside the closing scenario's own pumped coroutine and a failure there can still become that scenario's
own NUnit result (red in the Test Runner).

When `AfterFeature` is instead forced by `RunPendingAfterFeatures` (the suite-level `TestFinished`
trigger or the run-end backstop), the scenario that triggered it has already finished - and already
reported its own result - by the time the backstop runs, so a hook failure there can never retroactively
fail that test. `RunAfterFeatureAndRecord` still records it (an `[AfterFeature] Type.Method` entry, and a
cut-short pump's own entry) into the synthetic `[AfterFeature, forced]` report entry, exactly as before,
but that is now the *only* place such a failure would ever be visible, so it is also logged to the
console via `Debug.LogError`/`Debug.LogException` (which preserves the exception's own stack trace) -
unlike the normal path's failure, which needs no separate logging because it already becomes the test's
own (loudly visible) result.

## What's left to the builder

- Whether `FeatureContainer` needs its own `PickleCircularDependencyException`-style guard, or whether
  "never auto-constructs" makes that unreachable by construction (likely the latter - confirm once
  written).
- Exact XML doc wording for `[BeforeFeature]`/`[AfterFeature]`/`FeatureContainer`.
- Whether a dedicated ADR is warranted - a new public attribute pair, a new public `FeatureContainer`
  type, and a real behavior change to `ScenarioContainer.Resolve` - past comparable changes (ADR 0010,
  0014, 0016) suggest yes.
- Whether to extend `docs/ARCHITECTURE.md`'s Execution section the same way commit `062b1c1` did for
  step-level hooks.
