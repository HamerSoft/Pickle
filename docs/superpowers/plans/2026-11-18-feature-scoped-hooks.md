# Feature-Scoped Hooks and a Feature-Level DI Tier Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let `[BeforeFeature]`/`[AfterFeature]` hooks run exactly once per `.feature` file - around the first and last scenario of that feature *actually scheduled to run* in a given test execution, correct under tag/category filtering - with a new `FeatureContainer` DI tier that a `[BeforeFeature]` hook can populate and any step/hook class transparently falls back to when `ScenarioContainer` has nothing registered for the type it asked for.

**Architecture:** `HookRegistry` grows a third hook pair (`_beforeFeatures`/`_afterFeatures`), reusing its existing `HookEntry`/`Matches`/`NormalizeTags`/`RunAndRethrow`/`RunHooks` machinery, matched against `PickleFeature.Tags` instead of scenario tags. `FeatureContainer` is a small DI container (`Register`/`TryResolve`, never auto-constructs) living as a lazy field on `PickleFeatureRun` - the object `GherkinSuiteAttribute.BuildFeatureSuite` already constructs once per feature file and shares across every scenario test built for that suite. `ScenarioContainer` grows an optional `FeatureContainer parent` constructor argument: `Resolve` checks its own instances, then the parent's, before constructing fresh (and self-registers `parent` under `typeof(FeatureContainer)`, the same way it already self-registers itself, so a hook class asks for `FeatureContainer` via ordinary constructor injection - no method parameters, matching every existing Pickle hook). `PickleFeatureRun` also carries its feature's tags, the `FullName`s of its *real* scenario tests (excluding parse-error/invalid-outline placeholders), a nullable `ScheduledCount`, and started/finished counters with `MarkScenarioStarted`/`MarkScenarioFinished`. `ScenarioRunner.Run` gains an optional `PickleFeatureRun feature` parameter: when supplied, it fires `BeforeFeature` before this scenario's own `BeforeScenario` if `MarkScenarioStarted()` says this is the first, and `AfterFeature` after this scenario's own `AfterScenario` if `MarkScenarioFinished()` says this is the last - with the identical check folded into the existing abandoned-scenario `Cleanup()` routine for the case where the *last* scenario is the one abandoned. A new static pending-feature set in `ScenarioRunner`, drained by `PrettyReportCallbacks.RunFinished`, is the unconditional backstop for every other way a feature's remaining scenarios might never finish (filtered out, run stopped). `PrettyReportCallbacks.RunStarted` (currently a no-op) walks the already-filtered `ITestAdaptor` tree once per run to compute each feature's real `ScheduledCount`.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), `UnityEditor.TestTools.TestRunner.Api`, existing Pickle `Editor.Execution`/`Editor.Discovery`/`Editor.Reporting` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-18-feature-scoped-hooks-design.md`

## Global Constraints

- A `[BeforeFeature]`/`[AfterFeature]` hook method takes **no parameters** (matching every existing Pickle hook) - a hook class that wants the feature container asks for it via its own constructor, exactly like `ScenarioContainer` already self-registers itself for a class that asks for *it*.
- `[BeforeFeature]`/`[AfterFeature]` are tag-scoped exactly like the other hook pairs (ADR 0014): OR semantics over a tag list, matched against **`PickleFeature.Tags`**, never a scenario's own tags.
- `FeatureContainer.TryResolve` never constructs anything - it only returns what a `[BeforeFeature]` hook explicitly `Register`ed. `ScenarioContainer.Resolve` still constructs fresh (cached only in that scenario's own instances) for anything the feature container doesn't have.
- `ScenarioContainer`'s and `ScenarioRunner.Run`'s new parameters (`FeatureContainer parent = null`, `PickleFeatureRun feature = null`) are additive and optional - no existing call site in `ScenarioContainerTests`/`ScenarioRunnerTests`/production code changes behavior by omitting them.
- A parse-error or invalid-outline placeholder test (`BuildFailingTest`) is never counted as a feature's scheduled scenario - only tests built via `BuildScenarioTest` are.
- A `BeforeFeature` failure fails only the scenario that triggered it (with the hook's own error, recorded with a `[BeforeFeature]` prefix) - every later scenario in the feature proceeds normally; any type the failed hook never registered just falls back to ordinary per-scenario construction.
- `AfterFeature` must run exactly once per feature whose `BeforeFeature` ran, regardless of *why* its remaining scenarios never finish normally: a scenario failing/throwing (handled by the normal end-of-`Run` path), a scenario abandoned without disposal (folded into the existing `Cleanup()` routine), or the run stopping before the rest of the feature's scenarios even start (the `PrettyReportCallbacks.RunFinished` backstop).
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.
- New ADR: `docs/adr/0017-feature-scoped-hooks.md`, referencing the spec (Task 7).

## Review Focus

- **A feature with ten scenarios filtered down to two by an NUnit category** must still get exactly one `BeforeFeature` and one `AfterFeature` - never zero, never twice, and promptly (not deferred to the end of the whole run). Owned by Task 8 - see its postscript note below; Tasks 5/6 implemented a `RunStarted`-based mechanism that turned out, during the final whole-branch review, to rest on a false premise (`RunStarted` receives Unity's *unfiltered* tree, confirmed against the Test Framework source), so Task 8 corrects it.
- **A feature file with a malformed Scenario Outline alongside otherwise-valid scenarios** must not silently suppress `AfterFeature` for the valid ones - the placeholder test must never be counted toward `ScheduledCount`. Owned by Task 3.
- **`BeforeFeature` throwing** must fail only the triggering scenario, not every scenario in the feature, and a later scenario asking for a type `BeforeFeature` never got to register must still resolve it via ordinary per-scenario construction instead of throwing or silently sharing state with an unrelated scenario. Owned by Task 4.
- **A scenario abandoned (never disposed) while it happens to be the feature's last scheduled one** must still get `AfterFeature`, promptly - at the start of the next `Run` call (if any) or at run end, mirroring the existing scenario-level guarantee, not deferred past when a shared resource should have been released. Owned by Task 5.
- **Two unrelated features running in the same suite build** must never let one feature's `[BeforeFeature]`-registered instance leak into the other's scenarios, and a feature's `FeatureContainer` must never pick up an auto-constructed instance just because some scenario asked for an ordinary, unregistered type first. Owned by Task 2.

---

### Task 1: `HookRegistry` grows `BeforeFeature`/`AfterFeature` hook pairs

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs`
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Produces:
  - `BeforeFeatureAttribute(params string[] tags)` / `AfterFeatureAttribute(params string[] tags)`, each exposing `IReadOnlyList<string> Tags` - same shape as `BeforeStepAttribute`/`AfterStepAttribute`.
  - `HookRegistry.AddBeforeFeature(MethodInfo method, IReadOnlyList<string> tags = null)` / `AddAfterFeature(...)`.
  - `public IEnumerator RunBeforeFeature(ScenarioContainer container, IReadOnlyList<string> featureTags = null)` / `RunAfterFeature(...)`.
  - `internal IEnumerator RunBeforeFeature(ScenarioContainer container, IReadOnlyList<string> featureTags, List<HookFailure> failures)` / `RunAfterFeature(...)` - `featureTags` required (Task 4/5's only caller).
- Consumes: existing `HookEntry`, `Matches`, `NormalizeTags`, `RunAndRethrow`, `RunHooks` - unchanged, reused as-is for the new lists.

- [ ] **Step 1: Write the failing tests**

This is the same shape as the existing `BeforeStep`/`AfterStep` tests in this file - mirror them, substituting "Feature" for "Step" and a `featureTags` list for `scenarioTags`. Add alongside `FakeStepHooks`/`TaggedStepHooks`:

```csharp
[PickleIgnore]
class FakeFeatureHooks
{
    public static List<string> Calls = new();
    [BeforeFeature] public void Before() => Calls.Add("before-feature");
    [AfterFeature] public void After() => Calls.Add("after-feature");
}

[PickleIgnore]
class TaggedFeatureHooks
{
    public static List<string> Calls = new();
    [BeforeFeature] public void Untagged() => Calls.Add("untagged");
    [BeforeFeature("ui")] public void UiOnly() => Calls.Add("ui");
    [BeforeFeature("ui", "smoke")] public void UiOrSmoke() => Calls.Add("ui-or-smoke");
    [BeforeFeature("@needs-data")] public void NeedsDataOnly() => Calls.Add("needs-data");
}
```

```csharp
[Test]
public void RunBeforeFeature_InvokesEveryBeforeFeatureMethod()
{
    FakeFeatureHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(FakeFeatureHooks));

    var e = registry.RunBeforeFeature(new ScenarioContainer());
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "before-feature" }, FakeFeatureHooks.Calls);
}

[Test]
public void RunBeforeFeature_RethrowsAHooksOwnException_NotAReflectionWrapper()
{
    var registry = new HookRegistry();
    registry.AddBeforeFeature(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingBefore)));

    var thrown = Assert.Throws<System.InvalidOperationException>(() =>
    {
        var e = registry.RunBeforeFeature(new ScenarioContainer());
        while (e.MoveNext()) { }
    });
    Assert.AreEqual("before boom", thrown.Message);
}

[Test]
public void RunBeforeFeature_WithFeatureTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect()
{
    TaggedFeatureHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(TaggedFeatureHooks));

    var e = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "ui" });
    while (e.MoveNext()) { }

    CollectionAssert.AreEquivalent(new[] { "untagged", "ui", "ui-or-smoke" }, TaggedFeatureHooks.Calls);
}

[Test]
public void AddBeforeFeature_WithExplicitTags_OnlyRunsWhenAFeatureTagMatches()
{
    FakeFeatureHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.AddBeforeFeature(typeof(FakeFeatureHooks).GetMethod(nameof(FakeFeatureHooks.Before)), new[] { "slow" });

    var miss = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "other" });
    while (miss.MoveNext()) { }
    Assert.IsEmpty(FakeFeatureHooks.Calls);

    var hit = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "slow" });
    while (hit.MoveNext()) { }
    Assert.AreEqual(new[] { "before-feature" }, FakeFeatureHooks.Calls);
}
```

Add the remaining tests the same way, one for one, from their existing `...Step` counterparts (same assertions, same fixtures swapped to `FakeFeatureHooks`/`TaggedFeatureHooks`, same renamed `...Feature...` method under test): `RunAfterStep_RunsEveryAfterStepMethod_EvenWhenAnEarlierOneThrows` -> `RunAfterFeature_RunsEveryAfterFeatureMethod_EvenWhenAnEarlierOneThrows`, `RunBeforeStep_WithNoMatchingScenarioTags_OnlyRunsTheUntaggedHooks` -> `RunBeforeFeature_WithNoMatchingFeatureTags_OnlyRunsTheUntaggedHooks`, `BeforeStepAttribute_StripsALeadingAtFromItsTags` -> `BeforeFeatureAttribute_StripsALeadingAtFromItsTags`, `AfterStepAttribute_StripsALeadingAtFromItsTags` -> `AfterFeatureAttribute_StripsALeadingAtFromItsTags`.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "FakeFeatureHooks|TaggedFeatureHooks|RunBeforeFeature_|RunAfterFeature_|BeforeFeatureAttribute_|AfterFeatureAttribute_|AddBeforeFeature_"`
Expected: FAIL to compile (`BeforeFeatureAttribute`/`AfterFeatureAttribute`, `AddBeforeFeature`/`AddAfterFeature`, `RunBeforeFeature`/`RunAfterFeature` don't exist yet).

- [ ] **Step 3: Implement in `HookRegistry.cs`**

Add `BeforeFeatureAttribute`/`AfterFeatureAttribute` next to `BeforeStepAttribute`/`AfterStepAttribute`, identical shape. Add `_beforeFeatures`/`_afterFeatures` (`private readonly List<HookEntry>`). In `ScanMethod`, add two more `GetCustomAttribute<T>(inherit: false)` checks. Add `AddBeforeFeature`/`AddAfterFeature` mirroring `AddBeforeStep`/`AddAfterStep`. Add the public/internal `RunBeforeFeature`/`RunAfterFeature` overload pairs mirroring `RunBeforeStep`/`RunAfterStep` exactly (`stopAtFirstFailure: true` for before, `false` for after). Nothing else in the file changes - `RunAndRethrow`/`RunHooks`/`Matches`/`NormalizeTags` already operate on `List<HookEntry>` generically.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `HookRegistryTests` fixture with no filter. Repeat both against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: HookRegistry gains BeforeFeature/AfterFeature hook pairs"
```

---

### Task 2: `FeatureContainer` and `ScenarioContainer`'s parent fallback

**Files:**
- Create: `Editor/Discovery/FeatureContainer.cs`
- Modify: `Editor/Discovery/ScenarioContainer.cs`
- Test: `Tests/Editor/Discovery/ScenarioContainerTests.cs`
- Test: Create `Tests/Editor/Discovery/FeatureContainerTests.cs`

**Interfaces:**
- Produces:
  - `public class FeatureContainer { public void Register<T>(T instance); internal bool TryResolve(Type type, out object instance); }`
  - `ScenarioContainer`'s constructor becomes `public ScenarioContainer(FeatureContainer parent = null)`.
- Consumes: nothing new - `ScenarioContainer`'s existing `Register`/`Resolve` public surface is unchanged.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Discovery/FeatureContainerTests.cs`:

```csharp
[TestFixture]
public class FeatureContainerTests
{
    [Test]
    public void Register_SeedsAnInstance_ThatTryResolveThenReturns()
    {
        var container = new FeatureContainer();
        var seeded = new PlayerContext();
        container.Register(seeded);

        Assert.IsTrue(container.TryResolve(typeof(PlayerContext), out var resolved));
        Assert.AreSame(seeded, resolved);
    }

    [Test]
    public void TryResolve_WithNothingRegisteredForTheType_ReturnsFalse_AndNeverConstructsAnything()
    {
        var container = new FeatureContainer();
        Assert.IsFalse(container.TryResolve(typeof(PlayerContext), out var resolved));
        Assert.IsNull(resolved);
    }
}
```

(Reuses `PlayerContext` from `ScenarioContainerTests.cs`, same namespace.)

Add to `ScenarioContainerTests.cs`:

```csharp
[Test]
public void Resolve_WithAFeatureContainerParent_ReturnsWhatTheFeatureContainerHasRegistered()
{
    var feature = new FeatureContainer();
    var seeded = new PlayerContext();
    feature.Register(seeded);
    var container = new ScenarioContainer(feature);

    Assert.AreSame(seeded, container.Resolve(typeof(PlayerContext)));
}

[Test]
public void Resolve_PrefersThisScenariosOwnRegistration_OverTheFeatureContainers()
{
    var feature = new FeatureContainer();
    feature.Register(new PlayerContext());
    var container = new ScenarioContainer(feature);
    var ownInstance = new PlayerContext();
    container.Register(ownInstance);

    Assert.AreSame(ownInstance, container.Resolve(typeof(PlayerContext)));
}

[Test]
public void Resolve_WithAFeatureContainerParent_ButNothingRegisteredForTheType_StillConstructsFreshLikeToday()
{
    var container = new ScenarioContainer(new FeatureContainer());
    var steps = (InventorySteps)container.Resolve(typeof(InventorySteps));
    Assert.AreSame(container.Resolve(typeof(PlayerContext)), steps.Player);
}

[Test]
public void Resolve_InjectsTheFeatureContainerItself_IntoAClassThatAsksForIt()
{
    var feature = new FeatureContainer();
    var container = new ScenarioContainer(feature);
    var steps = (NeedsFeatureContainer)container.Resolve(typeof(NeedsFeatureContainer));
    Assert.AreSame(feature, steps.Features);
}

[Test]
public void Resolve_WithNoFeatureContainerParent_StillConstructsAFreshEmptyFeatureContainer_WhenAskedForOne()
{
    // No parent means Resolve falls through to its normal "construct fresh" path for FeatureContainer like
    // any other type - FeatureContainer has an implicit public parameterless constructor, so this succeeds
    // with an empty, throwaway instance rather than throwing. Harmless: nothing else ever sees it.
    var container = new ScenarioContainer();
    var steps = (NeedsFeatureContainer)container.Resolve(typeof(NeedsFeatureContainer));
    Assert.IsNotNull(steps.Features);
}
```

Add the fixture class next to `NeedsContainer`:

```csharp
class NeedsFeatureContainer
{
    public FeatureContainer Features;
    public NeedsFeatureContainer(FeatureContainer f) => Features = f;
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "FeatureContainerTests|Resolve_WithAFeatureContainerParent|Resolve_PrefersThisScenariosOwnRegistration|Resolve_InjectsTheFeatureContainerItself|Resolve_WithNoFeatureContainerParent"`
Expected: FAIL to compile (`FeatureContainer` doesn't exist yet; `ScenarioContainer`'s constructor doesn't take a parameter).

- [ ] **Step 3: Implement**

`Editor/Discovery/FeatureContainer.cs`:

```csharp
using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// A constructor-injection container scoped to one feature file, living as long as
    /// <see cref="HamerSoft.Pickle.Editor.Execution.PickleFeatureRun"/> does. Unlike
    /// <see cref="ScenarioContainer"/>, it never auto-constructs a type just because something asked for it -
    /// only what a <c>[BeforeFeature]</c> hook explicitly <see cref="Register{T}"/>s is feature-scoped; every
    /// other type still gets a fresh, scenario-scoped instance from <see cref="ScenarioContainer"/>.
    /// </summary>
    public class FeatureContainer
    {
        private readonly Dictionary<Type, object> _instances = new();

        /// <summary>Seeds the container with an existing instance, returned for every scenario's request of type T.</summary>
        public void Register<T>(T instance) => _instances[typeof(T)] = instance;

        /// <summary>Returns whatever was registered for <paramref name="type"/>, without ever constructing anything.</summary>
        internal bool TryResolve(Type type, out object instance) => _instances.TryGetValue(type, out instance);
    }
}
```

In `ScenarioContainer.cs`: add `private readonly FeatureContainer _parent;` and change the constructor to:

```csharp
public ScenarioContainer(FeatureContainer parent = null)
{
    _instances[typeof(ScenarioContainer)] = this;
    _parent = parent;
    if (parent != null)
        _instances[typeof(FeatureContainer)] = parent;
}
```

In `Resolve(Type type, List<Type> chain)`, between the existing `_instances.TryGetValue` check and the circular-dependency/construction logic, insert:

```csharp
if (_parent != null && _parent.TryResolve(type, out var fromFeature))
    return fromFeature;
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `ScenarioContainerTests` and `FeatureContainerTests` fixtures with no filter. Repeat against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/FeatureContainer.cs Editor/Discovery/ScenarioContainer.cs Tests/Editor/Discovery/ScenarioContainerTests.cs Tests/Editor/Discovery/FeatureContainerTests.cs
git commit -m "feat: add FeatureContainer and a ScenarioContainer parent-fallback"
```

---

### Task 3: `PickleFeatureRun` carries feature state; `BuildFeatureSuite` populates it

**Files:**
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (both `GherkinSuiteAttribute.BuildFeatureSuite` and the `PickleFeatureRun` class in the same file)
- Test: `Tests/Editor/Execution/PickleFeatureRunTests.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: `FeatureContainer` (Task 2).
- Produces, on `PickleFeatureRun`:
  - `public IReadOnlyList<string> FeatureTags { get; }` (ctor now `PickleFeatureRun(string featureName, Assembly stepAssembly, IReadOnlyList<string> featureTags = null)`).
  - `public FeatureContainer FeatureContainer { get; }` (lazy, same pattern as `Registries`).
  - `internal readonly HashSet<string> ScenarioTestNames` - every real scenario test's `FullName` for this feature.
  - `public int? ScheduledCount { get; }` (null until `SetScheduledCount` is called).
  - `internal void SetScheduledCount(int count)` - sets `ScheduledCount` and resets both counters to 0.
  - `internal bool MarkScenarioStarted()` / `internal bool MarkScenarioFinished()`.
  - `internal static readonly Dictionary<string, PickleFeatureRun> FeatureSuitesByFullName` - keyed by the generated suite's `FullName`.

- [ ] **Step 1: Write the failing tests**

`PickleFeatureRunTests.cs` - add:

```csharp
[Test]
public void MarkScenarioStarted_WithNoScheduledCountSet_AlwaysReportsFirst()
{
    var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
    Assert.IsTrue(run.MarkScenarioStarted());
    Assert.IsTrue(run.MarkScenarioStarted(), "no ScheduledCount: every call is treated as first, by design");
}

[Test]
public void MarkScenarioStarted_WithAScheduledCountSet_OnlyTheFirstCallReportsFirst()
{
    var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
    run.SetScheduledCount(2);
    Assert.IsTrue(run.MarkScenarioStarted());
    Assert.IsFalse(run.MarkScenarioStarted());
}

[Test]
public void MarkScenarioFinished_WithAScheduledCountSet_OnlyReportsLastOnceTheCountIsReached()
{
    var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
    run.SetScheduledCount(2);
    Assert.IsFalse(run.MarkScenarioFinished());
    Assert.IsTrue(run.MarkScenarioFinished());
}

[Test]
public void SetScheduledCount_ResetsBothCounters()
{
    var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
    run.SetScheduledCount(1);
    run.MarkScenarioStarted();
    run.MarkScenarioFinished();

    run.SetScheduledCount(1); // simulates a second RunStarted against a reused instance
    Assert.IsTrue(run.MarkScenarioStarted(), "counters must be back at zero");
}

[Test]
public void FeatureContainer_ReturnsTheSameInstance_OnRepeatedAccess()
{
    var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
    Assert.AreSame(run.FeatureContainer, run.FeatureContainer);
}
```

`GherkinSuiteAttributeTests.cs` - add:

```csharp
[Test]
public void BuildFeatureSuite_RecordsOnlyRealScenarioTests_NotTheOutlinePlaceholder_IntoScenarioTestNames()
{
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: F\n  Scenario: Fine\n    Given step one\n" +
        "  Scenario Outline: Bad\n    Given step <missing>\n    Examples:\n      | v |\n      | 1 |\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var suite = suites.Single(s => s.Name == "F");
        var run = PickleFeatureRun.FeatureSuitesByFullName[suite.FullName];

        Assert.AreEqual(2, suite.Tests.Count, "sanity: both the real scenario and the placeholder were built");
        Assert.AreEqual(1, run.ScenarioTestNames.Count, "only the real scenario test counts as scheduled");
        CollectionAssert.Contains(run.ScenarioTestNames, suite.Tests.Single(t => t.Name == "Fine").FullName);
    }
    finally { DeleteTempFeature(featurePath); }
}

[Test]
public void BuildFeatureSuite_SetsFeatureTags_FromTheFeaturesOwnTags_NotAnyScenariosTags()
{
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "@slow\nFeature: F\n  @smoke\n  Scenario: One\n    Given step one\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var suite = suites.Single(s => s.Name == "F");
        var run = PickleFeatureRun.FeatureSuitesByFullName[suite.FullName];

        Assert.AreEqual(new[] { "slow" }, run.FeatureTags);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "MarkScenarioStarted_|MarkScenarioFinished_|SetScheduledCount_|FeatureContainer_ReturnsTheSameInstance|BuildFeatureSuite_"`
Expected: FAIL to compile (none of the new members exist yet).

- [ ] **Step 3: Implement**

In the `PickleFeatureRun` class (`GherkinSuiteAttribute.cs`), add:

```csharp
public PickleFeatureRun(string featureName, Assembly stepAssembly, IReadOnlyList<string> featureTags = null)
{
    FeatureName = featureName;
    _stepAssembly = stepAssembly;
    FeatureTags = featureTags ?? Array.Empty<string>();
}

public IReadOnlyList<string> FeatureTags { get; }

internal readonly HashSet<string> ScenarioTestNames = new HashSet<string>();

FeatureContainer _featureContainer;
public FeatureContainer FeatureContainer => _featureContainer ??= new FeatureContainer();

public int? ScheduledCount { get; private set; }
int _started;
int _finished;

internal void SetScheduledCount(int count)
{
    ScheduledCount = count;
    _started = 0;
    _finished = 0;
}

/// <summary>Returns true the first time this is called since the last <see cref="SetScheduledCount"/> (or ever, if it was never called).</summary>
internal bool MarkScenarioStarted()
{
    _started++;
    return ScheduledCount == null || _started == 1;
}

/// <summary>Returns true once <paramref name="ScheduledCount"/> scenarios have finished (or on every call, if it was never set).</summary>
internal bool MarkScenarioFinished()
{
    _finished++;
    return ScheduledCount == null || _finished >= ScheduledCount.Value;
}

internal static readonly Dictionary<string, PickleFeatureRun> FeatureSuitesByFullName = new Dictionary<string, PickleFeatureRun>();
```

Extend the existing `ClearCacheOnCodeReload` (under `#if UNITY_7000_0_OR_NEWER`) to also clear `FeatureSuitesByFullName`, inside the same `lock (CacheLock)` block.

In `GherkinSuiteAttribute.BuildFeatureSuite`, right after `var suite = CreateSuite(markerType, suiteName);`, compute the feature's own tags and pass them into `PickleFeatureRun`, then register the suite:

```csharp
var featureTags = feature.Tags.Select(ScenarioStepListBuilder.StripTagPrefix).Distinct().ToList();
var run = new PickleFeatureRun(suite.Name, markerType.Assembly, featureTags);
PickleFeatureRun.FeatureSuitesByFullName[suite.FullName] = run;
```

(This replaces the existing `var run = new PickleFeatureRun(suite.Name, markerType.Assembly);` line.)

Right after `var test = BuildScenarioTest(markerType, suite, testName, run, scenarioCase);` (inside the scenario loop, the one case that reaches `suite.Add(test)` normally - **not** the `PickleOutlinePlaceholderException` catch block, which builds a failing placeholder via `BuildFailingTest` instead and must stay excluded), add:

```csharp
run.ScenarioTestNames.Add(test.FullName);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `PickleFeatureRunTests` and `GherkinSuiteAttributeTests` fixtures with no filter to confirm no regression. Repeat against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/PickleFeatureRunTests.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "feat: PickleFeatureRun carries feature tags, scheduled scenario names, and a FeatureContainer"
```

---

### Task 4: `ScenarioRunner.Run` fires `BeforeFeature`/`AfterFeature` on the normal path

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `HookRegistry.RunBeforeFeature`/`RunAfterFeature` (Task 1); `PickleFeatureRun.MarkScenarioStarted`/`MarkScenarioFinished`/`FeatureTags` (Task 3).
- Produces: `ScenarioRunner.Run` gains a 6th, optional parameter: `PickleFeatureRun feature = null`.

- [ ] **Step 1: Write the failing tests**

Add to `ScenarioRunnerTests.cs`, alongside `ExplicitHooks`:

```csharp
class ExplicitFeatureHooks
{
    public static List<string> Calls = new();
    public void ThrowingBeforeFeature() => throw new InvalidOperationException("before-feature boom");
    public void RecordingBeforeFeature() => Calls.Add("before-feature");
    public void RecordingAfterFeature() => Calls.Add("after-feature");
}
```

```csharp
[Test]
public void Run_WithAFeature_FiresBeforeFeatureOnlyOnTheFirstOfTwoScheduledScenarios()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2);
    var hooks = new HookRegistry();
    hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)));

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
    Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls);

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
    Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls, "BeforeFeature must not run again for the second scenario");
    ReportAccumulator.Drain();
}

[Test]
public void Run_WithAFeature_FiresAfterFeatureOnlyOnceTheLastOfTwoScheduledScenariosFinishes()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2);
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
    CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls);

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
    Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
    ReportAccumulator.Drain();
}

[Test]
public void Run_WithNoFeatureArgument_NeverFiresFeatureHooks_AndBehavesExactlyAsBefore()
{
    var hooks = new HookRegistry();
    hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)));

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks));

    CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls);
    Assert.IsTrue(ReportAccumulator.Drain().Single().Passed);
}

[Test]
public void Run_WhenBeforeFeatureThrows_FailsOnlyTheTriggeringScenario_SkipsItsBeforeScenarioAndSteps_ButStillRunsAfterScenario()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(1);
    var hooks = new HookRegistry();
    hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.ThrowingBeforeFeature)));
    hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingAfter)));

    var thrown = Assert.Throws<InvalidOperationException>(() =>
        RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature)));

    Assert.AreEqual("before-feature boom", thrown.Message);
    CollectionAssert.IsEmpty(RecordingSteps.Calls, "BeforeScenario/steps must never run after a BeforeFeature failure");
    Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls, "AfterScenario still runs");
    var recorded = ReportAccumulator.Drain().Single();
    Assert.IsFalse(recorded.Passed);
    StringAssert.StartsWith("[BeforeFeature] ExplicitFeatureHooks.ThrowingBeforeFeature", recorded.Steps[0].StepText);
}

[Test]
public void Run_WhenAfterFeatureThrowsOnAnOtherwisePassingScenario_ItBecomesThatScenariosFailure()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(1);
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingAfter))); // reuses the existing "after boom" fixture

    var thrown = Assert.Throws<InvalidOperationException>(() =>
        RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature)));

    Assert.AreEqual("after boom", thrown.Message);
    var recorded = ReportAccumulator.Drain().Single();
    Assert.IsFalse(recorded.Passed);
    Assert.IsTrue(recorded.Steps[0].Passed, "the step itself passed");
    StringAssert.StartsWith("[AfterFeature] ExplicitHooks.ThrowingAfter", recorded.Steps[1].StepText);
}

[Test]
public void Run_FeatureHooks_AreScopedByTheFeaturesOwnTags_NotTheScenarios()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly, new[] { "slow" });
    feature.SetScheduledCount(1);
    var hooks = new HookRegistry();
    hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)), new[] { "slow" });
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui" }); // scenario tags are irrelevant here

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks, feature));

    Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls);
    ReportAccumulator.Drain();
}
```

Add `ExplicitFeatureHooks.Calls.Clear();` to `[SetUp]`.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Run_WithAFeature_|Run_WithNoFeatureArgument_|Run_WhenBeforeFeatureThrows_|Run_WhenAfterFeatureThrows_|Run_FeatureHooks_"`
Expected: FAIL to compile (`Run` has no 6th parameter yet).

- [ ] **Step 3: Implement in `ScenarioRunner.cs`**

Add the new signature and two new prefixes next to the existing ones:

```csharp
private const string BEFORE_FEATURE_HOOK_PREFIX = "[BeforeFeature] ";
private const string AFTER_FEATURE_HOOK_PREFIX = "[AfterFeature] ";

public static IEnumerator Run(PickleScenarioCase scenarioCase, string featureName, StepRegistry registry,
    ScenarioContainer container, HookRegistry hooks, PickleFeatureRun feature = null)
```

Inside the main `try` block, right after `container.Register<IStepContext>(stepContext);` and before the existing `var beforeFailures = ...`, insert:

```csharp
if (feature != null && feature.MarkScenarioStarted())
{
    RegisterPendingAfterFeature(feature, hooks);
    var beforeFeatureFailures = new List<HookFailure>();
    var beforeFeature = hooks.RunBeforeFeature(container, feature.FeatureTags, beforeFeatureFailures);
    try
    {
        while (beforeFeature.MoveNext())
            yield return beforeFeature.Current;
    }
    finally
    {
        (beforeFeature as IDisposable)?.Dispose();
    }

    if (beforeFeatureFailures.Count > 0)
    {
        var f = beforeFeatureFailures[0];
        stepResults.Add(new PickleStepResult(BEFORE_FEATURE_HOOK_PREFIX + f.HookName, false, f.Exception.Message));
        failure = f.Exception;
    }
}
```

Then wrap the existing `var beforeFailures = ...` through the `else { foreach (var step in scenarioCase.Steps) { ... } }` block (today's whole BeforeScenario+steps section) in `if (failure == null) { ...unchanged... }` - so a `BeforeFeature` failure skips it exactly the way a `BeforeScenario` failure already skips the step loop.

After the existing AfterScenario block's `foreach (var f in afterFailures) { ... }` loop (still inside the same `try`, before its closing brace), append:

```csharp
if (feature != null && feature.MarkScenarioFinished())
{
    var afterFeatureFailures = new List<HookFailure>();
    var afterFeature = hooks.RunAfterFeature(container, feature.FeatureTags, afterFeatureFailures);
    try
    {
        while (afterFeature.MoveNext())
            yield return afterFeature.Current;
    }
    finally
    {
        (afterFeature as IDisposable)?.Dispose();
    }

    foreach (var f in afterFeatureFailures)
    {
        stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX + f.HookName, false, f.Exception.Message));
        if (failure == null)
            failure = f.Exception;
    }

    UnregisterPendingAfterFeature(feature);
}
```

Add two small private static helpers (used here and by Task 5). The pending set stores each feature's `HookRegistry` alongside it - **not** `feature.Hooks` (which would re-trigger `PickleFeatureRun`'s own lazy assembly scan and could resolve a different registry than the one this scenario actually ran with, something every unit test in this plan relies on being exact since they build `HookRegistry`s by hand via `Add*`, not attribute scanning):

```csharp
private static readonly Dictionary<PickleFeatureRun, HookRegistry> PendingAfterFeature = new Dictionary<PickleFeatureRun, HookRegistry>();

private static void RegisterPendingAfterFeature(PickleFeatureRun feature, HookRegistry hooks) => PendingAfterFeature[feature] = hooks;
private static void UnregisterPendingAfterFeature(PickleFeatureRun feature) => PendingAfterFeature.Remove(feature);
```

(Task 5 adds the code that actually drains `PendingAfterFeature`; this task only populates/depopulates it correctly on the normal path.)

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `ScenarioRunnerTests` fixture with no filter to confirm no regression. Repeat against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: ScenarioRunner.Run fires BeforeFeature/AfterFeature around a feature's first/last scenario"
```

---

### Task 5: Guaranteeing `AfterFeature` - abandoned-scenario cleanup and the run-end backstop

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs`
- Modify: `Editor/Reporting/PrettyReportCallbacks.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`
- Test: Create `Tests/Editor/Reporting/PrettyReportCallbacksTests.cs`

**Interfaces:**
- Consumes: `PendingAfterFeature`, `RegisterPendingAfterFeature`/`UnregisterPendingAfterFeature` (Task 4); `PickleFeatureRun.FeatureSuitesByFullName`/`ScenarioTestNames`/`SetScheduledCount` (Task 3).
- Produces: `internal static void ScenarioRunner.RunPendingAfterFeatures()` (called from `PrettyReportCallbacks.RunFinished`, mirroring `RunPendingCleanup()`). `PrettyReportCallbacks.Callbacks` becomes `internal` (was `private`) so tests can drive it directly, the same visibility `HookRegistry`/`ScenarioRunner` already use for their test-reachable internals.

- [ ] **Step 1: Write the failing tests**

In `ScenarioRunnerTests.cs`, extend `StartAndAbandon` to optionally take a `PickleFeatureRun`:

```csharp
static IEnumerator StartAndAbandon(HookRegistry hooks, string name = "abandoned", PickleFeatureRun feature = null)
{
    var abandoned = ScenarioRunner.Run(new PickleScenarioCase(name, new[] { Step("step two waits a frame") }),
        "F", Registry(), new ScenarioContainer(), hooks, feature);
    Assert.IsTrue(abandoned.MoveNext());
    return abandoned;
}
```

```csharp
[Test]
public void RunPendingCleanup_WhenTheAbandonedScenarioWasTheFeaturesLastScheduledOne_AlsoRunsAfterFeature()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(1);
    var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

    StartAndAbandon(hooks, feature: feature);
    ScenarioRunner.RunPendingCleanup();

    Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
    Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
    ReportAccumulator.Drain();
}

[Test]
public void RunPendingCleanup_WhenTheAbandonedScenarioWasNotTheFeaturesLastScheduledOne_DoesNotRunAfterFeature()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2); // one more scenario is still expected
    var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

    StartAndAbandon(hooks, feature: feature);
    ScenarioRunner.RunPendingCleanup();

    CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls);
    ReportAccumulator.Drain();
}

[Test]
public void RunPendingAfterFeatures_ForcesAndRecords_EveryStillPendingFeature_ThenIsANoOp()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2); // the second scenario never starts - run "stopped" early
    var hooks = new HookRegistry();
    hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)));
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
    ReportAccumulator.Drain();
    Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet");

    ScenarioRunner.RunPendingAfterFeatures();

    Assert.AreEqual(new[] { "before-feature", "after-feature" }, ExplicitFeatureHooks.Calls);
    CollectionAssert.IsNotEmpty(ReportAccumulator.Drain());

    ScenarioRunner.RunPendingAfterFeatures(); // nothing left pending
    Assert.AreEqual(new[] { "before-feature", "after-feature" }, ExplicitFeatureHooks.Calls);
}
```

`Tests/Editor/Reporting/PrettyReportCallbacksTests.cs` (new file):

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Reporting;
using HamerSoft.Pickle.Tests.Editor.Execution; // ExplicitFeatureHooks, from Task 4's ScenarioRunnerTests.cs
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEditor.TestTools.TestRunner.Api;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    /// <summary>Minimal ITestAdaptor fake: only FullName/Children/IsSuite matter to RunStarted's tree walk.</summary>
    class FakeTestAdaptor : ITestAdaptor
    {
        public string FullName { get; set; }
        public IEnumerable<ITestAdaptor> Children { get; set; } = Array.Empty<ITestAdaptor>();
        public bool IsSuite => true;
        public bool HasChildren => true;
        public string Id => throw new NotImplementedException();
        public string Name => throw new NotImplementedException();
        public int TestCaseCount => throw new NotImplementedException();
        public ITestAdaptor Parent => throw new NotImplementedException();
        public int TestCaseTimeout => throw new NotImplementedException();
        public ITypeInfo TypeInfo => throw new NotImplementedException();
        public IMethodInfo Method => throw new NotImplementedException();
        public string[] Categories => throw new NotImplementedException();
        public bool IsTestAssembly => throw new NotImplementedException();
        public RunState RunState => throw new NotImplementedException();
        public string Description => throw new NotImplementedException();
        public string SkipReason => throw new NotImplementedException();
        public string ParentId => throw new NotImplementedException();
        public string ParentFullName => throw new NotImplementedException();
        public string UniqueName => throw new NotImplementedException();
        public string ParentUniqueName => throw new NotImplementedException();
        public int ChildIndex => throw new NotImplementedException();
        public TestMode TestMode => throw new NotImplementedException();
    }

    public class PrettyReportCallbacksTests
    {
        [TearDown]
        public void TearDown() => PickleFeatureRun.FeatureSuitesByFullName.Clear();

        [Test]
        public void RunStarted_SetsScheduledCount_ToOnlyTheScenarioTestsPresentInTheFilteredTree()
        {
            var run = new PickleFeatureRun("F", GetType().Assembly);
            run.ScenarioTestNames.Add("Suite.F.One");
            run.ScenarioTestNames.Add("Suite.F.Two");
            run.ScenarioTestNames.Add("Suite.F.Three"); // filtered out below - must not count
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = run;

            var filteredTree = new FakeTestAdaptor
            {
                FullName = "root",
                Children = new ITestAdaptor[]
                {
                    new FakeTestAdaptor
                    {
                        FullName = "Suite.F",
                        Children = new ITestAdaptor[]
                        {
                            new FakeTestAdaptor { FullName = "Suite.F.One" },
                            new FakeTestAdaptor { FullName = "Suite.F.Two" },
                        }
                    }
                }
            };

            new PrettyReportCallbacks.Callbacks().RunStarted(filteredTree);

            Assert.AreEqual(2, run.ScheduledCount);
        }

        [Test]
        public void RunFinished_ForcesAStillPendingAfterFeature()
        {
            // Genuinely register "pending" the only way production code does: run one scenario (zero steps -
            // trivially passes) of a two-scenario feature through ScenarioRunner.Run itself. BeforeFeature fires
            // and registers the feature as pending; the second scenario never runs, so AfterFeature never fires
            // on the normal path.
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
            ExplicitFeatureHooks.Calls.Clear();

            var e = ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                new StepRegistry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature);
            while (e.MoveNext()) { }
            ReportAccumulator.Drain();
            Assert.IsEmpty(ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet - only one of two scheduled scenarios ran");

            new PrettyReportCallbacks.Callbacks().RunFinished(null); // RunFinished never reads its argument today

            Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
            CollectionAssert.IsNotEmpty(ReportAccumulator.Drain());
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "RunPendingCleanup_WhenTheAbandonedScenarioWas|RunPendingAfterFeatures_|PrettyReportCallbacksTests"`
Expected: FAIL to compile (`RunPendingAfterFeatures` doesn't exist; `PrettyReportCallbacks.Callbacks` is `private`).

- [ ] **Step 3: Implement**

Add `using System.Linq;` to `ScenarioRunner.cs`'s usings (not there today - needed below for `PendingAfterFeature.ToArray()`).

In `ScenarioRunner.cs`'s `Cleanup()` local function (inside `Run`), inside the existing `if (!afterHooksStarted) { ... }` block, right after the existing `after`-pump's `finally` (which disposes it and records `afterFailures`) and before `finished = true;`, insert:

```csharp
if (feature != null && feature.MarkScenarioFinished())
{
    var afterFeatureFailures = new List<HookFailure>();
    var afterFeature = hooks.RunAfterFeature(container, feature.FeatureTags, afterFeatureFailures);
    try
    {
        while (afterFeature.MoveNext())
            yield return afterFeature.Current;
    }
    finally
    {
        (afterFeature as IDisposable)?.Dispose();
        foreach (var f in afterFeatureFailures)
            stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX + f.HookName, false, f.Exception.Message));
    }
    UnregisterPendingAfterFeature(feature);
}
```

Add, next to `RunPendingCleanup`:

```csharp
/// <summary>
/// Forces AfterFeature for every feature whose BeforeFeature ran but whose remaining scenarios will never
/// finish normally (the run was stopped, or the rest were filtered out) - the unconditional backstop beyond
/// the normal end-of-Run and abandoned-scenario-cleanup paths. Bounded the same way RunPendingCleanup is.
/// </summary>
internal static void RunPendingAfterFeatures()
{
    foreach (var entry in PendingAfterFeature.ToArray())
    {
        RunBounded(RunAfterFeatureAndRecord(entry.Key, entry.Value));
    }
}

private static IEnumerator RunAfterFeatureAndRecord(PickleFeatureRun feature, HookRegistry hooks)
{
    var stepResults = new List<PickleStepResult>();
    var failures = new List<HookFailure>();
    var container = new ScenarioContainer(feature.FeatureContainer);
    var after = hooks.RunAfterFeature(container, feature.FeatureTags, failures);
    try
    {
        while (after.MoveNext())
            yield return after.Current;
    }
    finally
    {
        (after as IDisposable)?.Dispose();
    }

    foreach (var f in failures)
        stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX + f.HookName, false, f.Exception.Message));

    UnregisterPendingAfterFeature(feature);
    ReportAccumulator.Record(new PickleScenarioResult
    {
        FeatureName = feature.FeatureName,
        ScenarioTestName = "[AfterFeature, forced at run end]",
        Steps = stepResults
    });
}
```

In `PrettyReportCallbacks.cs`: change `private class Callbacks : ICallbacks` to `internal class Callbacks : ICallbacks`. Implement `RunStarted`:

```csharp
public void RunStarted(ITestAdaptor testsToRun) => ComputeScheduledFeatureCounts(testsToRun);
```

Add the private recursive helper on the outer `PrettyReportCallbacks` class:

```csharp
private static void ComputeScheduledFeatureCounts(ITestAdaptor node)
{
    if (PickleFeatureRun.FeatureSuitesByFullName.TryGetValue(node.FullName, out var run))
    {
        var scheduled = 0;
        foreach (var child in node.Children)
            if (run.ScenarioTestNames.Contains(child.FullName))
                scheduled++;
        run.SetScheduledCount(scheduled);
    }

    foreach (var child in node.Children)
        ComputeScheduledFeatureCounts(child);
}
```

In `RunFinished`, add the new call next to the existing `ScenarioRunner.RunPendingCleanup();`:

```csharp
public void RunFinished(ITestResultAdaptor result)
{
    ScenarioRunner.RunPendingCleanup();
    ScenarioRunner.RunPendingAfterFeatures();
    PrettyReportWriter.WriteToFile(ReportAccumulator.Drain(), ReportPath);
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `ScenarioRunnerTests` and new `PrettyReportCallbacksTests` fixtures with no filter. Repeat against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Editor/Reporting/PrettyReportCallbacks.cs Tests/Editor/Execution/ScenarioRunnerTests.cs Tests/Editor/Reporting/PrettyReportCallbacksTests.cs
git commit -m "feat: guarantee AfterFeature via abandoned-scenario cleanup and a run-end backstop"
```

---

### Task 6: End-to-end wiring through `RunPickleScenario`, and a full-pipeline test

**Files:**
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleScenarioTestMethods.RunPickleScenario`)
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 1-5.
- Produces: no new public surface - this wires the production call path.

- [ ] **Step 1: Write the failing test**

Add to `GherkinSuiteAttributeTests.cs`:

```csharp
class SharedSceneLoader { public int LoadCount; }

// Deliberately NOT [PickleIgnore], same reasoning as ColorParameterTypeSteps above: BuildFeatureSuite's
// PickleFeatureRun always scans the real markerType.Assembly for its HookRegistry/StepRegistry (there is no
// way to hand it a pre-built one), so proving the real end-to-end pipeline requires real attribute discovery.
// Both hooks are untagged, so they also fire for every *other* feature built anywhere else in this assembly's
// tests - harmless (each feature gets its own FeatureContainer; nothing else asserts on EndToEndFeatureHooks.Calls
// or uses the step text "the scene is loaded"), but worth knowing before adding an unrelated feature/test here.
class EndToEndFeatureHooks
{
    public static List<string> Calls = new();
    private readonly FeatureContainer _features;
    public EndToEndFeatureHooks(FeatureContainer features) => _features = features;

    [BeforeFeature]
    public void Before()
    {
        Calls.Add("before-feature");
        _features.Register(new SharedSceneLoader { LoadCount = 1 });
    }

    [AfterFeature] public void After() => Calls.Add("after-feature");
}

class SceneLoaderSteps
{
    private readonly SharedSceneLoader _loader;
    public SceneLoaderSteps(SharedSceneLoader loader) => _loader = loader;

    [Given("the scene is loaded")]
    public void SceneIsLoaded() => EndToEndFeatureHooks.Calls.Add("saw-load-count:" + _loader.LoadCount);
}

[Test]
public void BuildFeatureSuite_RunsBeforeFeatureOnce_SharesOneFeatureContainerInstance_AndRunsAfterFeatureOnce_AcrossThreeScenarios()
{
    EndToEndFeatureHooks.Calls.Clear();
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: Shared scene\n" +
        "  Scenario: One\n    Given the scene is loaded\n" +
        "  Scenario: Two\n    Given the scene is loaded\n" +
        "  Scenario: Three\n    Given the scene is loaded\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var suite = suites.Single(s => s.Name == "Shared scene");
        var run = PickleFeatureRun.FeatureSuitesByFullName[suite.FullName];
        run.SetScheduledCount(suite.Tests.Count); // simulates what PrettyReportCallbacks.RunStarted does on a real run

        foreach (var test in suite.Tests.Cast<TestMethod>())
        {
            var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
            while (enumerator.MoveNext()) { }
        }

        Assert.AreEqual(new[]
        {
            "before-feature",
            "saw-load-count:1",
            "saw-load-count:1",
            "saw-load-count:1",
            "after-feature",
        }, EndToEndFeatureHooks.Calls);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "BuildFeatureSuite_RunsBeforeFeatureOnce_"`
Expected: FAIL - `before-feature`/`after-feature` never appear (the hooks are discovered by `PickleFeatureRun.For`'s assembly scan, since `EndToEndFeatureHooks`/`SceneLoaderSteps` are not `[PickleIgnore]`, but `RunPickleScenario` never calls `RunBeforeFeature`/`RunAfterFeature` yet, and the `ScenarioContainer` it builds has no `FeatureContainer` parent, so `SceneLoaderSteps` can never resolve `SharedSceneLoader`).

- [ ] **Step 3: Implement**

In `PickleScenarioTestMethods.RunPickleScenario`:

```csharp
public static IEnumerator RunPickleScenario(PickleFeatureRun feature, PickleScenarioCase scenarioCase)
{
    var registry = feature.Registry;
    var container = new ScenarioContainer(feature.FeatureContainer);
    container.Register(registry);
    container.Register<IStepClock>(new UnityStepClock());
    return ScenarioRunner.Run(scenarioCase, feature.FeatureName, registry, container, feature.Hooks, feature);
}
```

(This is the only change in this task - every piece it calls into already exists from Tasks 1-5.)

- [ ] **Step 4: Run the test to verify it passes**

Run the same filter as Step 2, then the full `GherkinSuiteAttributeTests` fixture with no filter to confirm no regression (this is the path every other scenario-execution test in that file already exercises). Then run the **entire** EditMode suite with no filter, and the PlayMode suite, to catch any interaction with unrelated fixtures. Repeat all of it against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "feat: wire FeatureContainer and feature hooks through RunPickleScenario"
```

---

### Task 7: ADR and architecture docs

**Files:**
- Create: `docs/adr/0017-feature-scoped-hooks.md`
- Modify: `docs/adr/README.md` (index table)
- Modify: `docs/ARCHITECTURE.md`

No new tests - this documents the decisions Tasks 1-6 already implemented and verified.

- [ ] **Step 1: Write `docs/adr/0017-feature-scoped-hooks.md`**

Follow the existing four-part format (see `docs/adr/0016-step-level-hooks.md`): **Context** (the "same slow scene load re-runs every scenario" pain point from the board card and spec's Intent section - no tier longer-lived than a scenario existed before this). **Decision** (summarize this plan's spec: `HookRegistry` grows `[BeforeFeature]`/`[AfterFeature]`, tag-scoped against `PickleFeature.Tags`; `FeatureContainer` is a DI tier parallel to `ScenarioContainer` that never auto-constructs, living on `PickleFeatureRun`; `ScenarioContainer` falls back to its parent `FeatureContainer` before constructing fresh, and self-registers it the same way it self-registers itself; "first"/"last" scenario of a feature is tracked via a `ScheduledCount` computed from the already-filtered test tree in `PrettyReportCallbacks.RunStarted` - not the unfiltered build-time total - so tag/category-filtered runs still get exactly one `BeforeFeature`/`AfterFeature`; `AfterFeature` is guaranteed via three paths depending on how the feature's scenarios actually finish: the normal end-of-`Run` path, the existing abandoned-scenario `Cleanup()` routine, and a new run-end backstop in `PrettyReportCallbacks.RunFinished` for scenarios that never even start). **Consequences** (existing scenarios/features with no feature hooks are unaffected - `ScenarioContainer`'s and `Run`'s new parameters are optional; a `BeforeFeature` failure only fails the triggering scenario, not the whole feature; a parse-error/invalid-outline placeholder test is never counted toward a feature's schedule). **References** (the spec at `docs/superpowers/specs/2026-11-18-feature-scoped-hooks-design.md` and the board card at `Pickle/boards/backlog/in-progress/feature-scoped-hooks-and-dependency-injection-tier.md`).

- [ ] **Step 2: Add the row to `docs/adr/README.md`'s index table**

`| [0017](0017-feature-scoped-hooks.md) | Feature-scoped hooks and a feature-level DI tier | Accepted |`

- [ ] **Step 3: Update `docs/ARCHITECTURE.md`**

Amend the `HookRegistry` bullet to add that it also scans for `[BeforeFeature]`/`[AfterFeature]`, tag-scoped against the feature's own tags rather than a scenario's. Amend the `GherkinSuiteAttribute`/`PickleFeatureRun` bullet to note `PickleFeatureRun` now also carries a lazily-built `FeatureContainer`, its feature's tags, its real scenario test names, and a `ScheduledCount` computed per-run from the filtered test tree. Amend the `ScenarioRunner.Run` bullet to note it fires `BeforeFeature`/`AfterFeature` around a feature's first/last scheduled scenario when given a `PickleFeatureRun`, with `AfterFeature` guaranteed via the abandoned-scenario cleanup path and a run-end backstop in `PrettyReportCallbacks`. Add a short note under "Discovery" that `ScenarioContainer` can take an optional `FeatureContainer` parent and falls back to it before constructing a type fresh.

- [ ] **Step 4: Commit**

```bash
git add docs/adr/0017-feature-scoped-hooks.md docs/adr/README.md docs/ARCHITECTURE.md
git commit -m "docs: record the feature-scoped-hooks ADR and update the architecture note"
```

---

### Task 8: Fix `AfterFeature` under filtered runs; harden the backstop's container and reporting

**Postscript, added after Tasks 1-7 were implemented, reviewed, and merged.** The final whole-branch
review found that `PrettyReportCallbacks.RunStarted`'s premise - that `testsToRun` is the already-filtered
tree - is false (`ICallbacks.RunStarted`'s own XML doc says "the full loaded test tree"; confirmed against
`UnityEditor.TestTools.TestRunner.TestRunner.EditModeRunner.cs`, which invokes it with `m_Runner.LoadedTest`
*before* the run's filter is applied). Under any real filter (a category/tag filter, "Run Selected" on one
scenario, re-running only failed tests), `ScheduledCount` is always the feature's unfiltered total,
`AfterFeature` never fires on the normal/`Cleanup()` path, and always falls through to the run-end
backstop - late, and only ever bounded/synchronous. Two further issues follow directly from the backstop
now being a *common* path instead of a rare one: it records a report entry even when nothing went wrong
(misleading noise for the common case), and its container lacks the baseline registrations
(`StepRegistry`, `IStepClock`) the normal path always provides, so an `[AfterFeature]` hook using either
would work on the normal path and fail on this one.

This was empirically verified (see `docs/superpowers/specs/2026-11-18-feature-scoped-hooks-design.md`'s
"Addendum" section, added after this task was scoped) against a real Editor run, in all three cases - no
filter, filtered to one of several scenarios, filtered to exclude the whole feature - that
`ICallbacks.TestStarted`/`TestFinished` fire for *suite*-level nodes too (not just leaf tests), bracketing
exactly a suite's actually-selected children, exactly once, only when at least one child was selected.
That is filter-correct by construction, with no counting needed, and is the fix this task applies.
`BeforeFeature`'s own timing needs no change - `MarkScenarioStarted`'s `_started == 1` condition already
only becomes true on a feature's first real `Run()` call, which is inherently already filter-correct.

**Files:**
- Modify: `Editor/Reporting/PrettyReportCallbacks.cs`
- Modify: `Editor/Execution/ScenarioRunner.cs` (`RunAfterFeatureAndRecord` only)
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun` only - new helper; `RunPickleScenario` calls it instead of building its container inline)
- Test: `Tests/Editor/Reporting/PrettyReportCallbacksTests.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `ScenarioRunner.RunPendingAfterFeatures()` (existing, from Task 5 - unchanged signature, called from one more place).
- Produces: `PickleFeatureRun.BuildScenarioContainer()` - `internal ScenarioContainer BuildScenarioContainer()`, returning a `ScenarioContainer` parented on `this.FeatureContainer` and pre-registered with `this.Registry` and a fresh `UnityStepClock` - the exact baseline `RunPickleScenario` already builds by hand today.

- [ ] **Step 1: Write the failing tests**

In `Tests/Editor/Reporting/PrettyReportCallbacksTests.cs`, add:

```csharp
[Test]
public void TestFinished_ForASuiteNode_ForcesAStillPendingAfterFeature()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2); // wrong on purpose - simulates what RunStarted's unfiltered count would set
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
    PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
    ExplicitFeatureHooks.Calls.Clear();

    // Only one of the feature's two "scheduled" scenarios actually runs (simulating a filtered run) -
    // the normal in-Run() path's MarkScenarioFinished() check never becomes true.
    var e = ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
        new StepRegistry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature);
    while (e.MoveNext()) { }
    ReportAccumulator.Drain();
    Assert.IsEmpty(ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet via the normal path");

    var suiteNode = new FakeTestAdaptor { FullName = "Suite.F", IsSuite = true };
    new PrettyReportCallbacks.Callbacks().TestFinished(new FakeTestResultAdaptor { Test = suiteNode });

    Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
}

[Test]
public void TestFinished_ForALeafNode_OrAnUnknownSuite_DoesNotForceAnything()
{
    var leaf = new FakeTestAdaptor { FullName = "Suite.F.One", IsSuite = false };
    var unknownSuite = new FakeTestAdaptor { FullName = "Suite.NotAFeature", IsSuite = true };

    Assert.DoesNotThrow(() => new PrettyReportCallbacks.Callbacks().TestFinished(new FakeTestResultAdaptor { Test = leaf }));
    Assert.DoesNotThrow(() => new PrettyReportCallbacks.Callbacks().TestFinished(new FakeTestResultAdaptor { Test = unknownSuite }));
}
```

This needs a minimal `FakeTestResultAdaptor : ITestResultAdaptor` alongside the existing `FakeTestAdaptor`
in that file - only `Test` needs a real value; every other member can throw `NotImplementedException` the
same way `FakeTestAdaptor`'s unused members already do. Read `ITestResultAdaptor`'s real member list in
this project's vendored `UnityEditor.TestTools.TestRunner.Api` before writing it (same caution the Task 5
brief already gave for `ITestAdaptor` - this Unity version's real interface is the source of truth, not a
guess).

In `Tests/Editor/Execution/ScenarioRunnerTests.cs`, add:

```csharp
[Test]
public void RunAfterFeatureAndRecord_WhenNothingFailed_RecordsNothing()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
    ExplicitFeatureHooks.Calls.Clear();

    // Register it pending the same way BeforeFeature already does, then force it via the public entry point.
    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
        Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
    ReportAccumulator.Drain();

    ScenarioRunner.RunPendingAfterFeatures(); // nothing pending - the scenario above already completed and self-fired

    // Re-register it pending by hand via a second feature instance that never gets its own AfterFeature through Run,
    // to isolate RunAfterFeatureAndRecord's own recording behavior from Run's.
    var pendingOnly = new PickleFeatureRun("F2", GetType().Assembly);
    pendingOnly.SetScheduledCount(2);
    var hooks2 = new HookRegistry();
    hooks2.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", Array.Empty<PickleStep>()), "F2",
        Registry(), new ScenarioContainer(pendingOnly.FeatureContainer), hooks2, pendingOnly));
    ReportAccumulator.Drain();

    ScenarioRunner.RunPendingAfterFeatures();

    Assert.AreEqual(new[] { "after-feature", "after-feature" }, ExplicitFeatureHooks.Calls);
    CollectionAssert.IsEmpty(ReportAccumulator.Drain(), "a successful forced AfterFeature with no failures must not add a fake report entry");
}

[Test]
public void RunAfterFeatureAndRecord_WhenAHookFails_StillRecordsIt()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2);
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.ThrowingAfter))); // reuses the existing "after boom" fixture, registered as an AfterFeature hook here

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
        Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
    ReportAccumulator.Drain();

    ScenarioRunner.RunPendingAfterFeatures();

    var recorded = ReportAccumulator.Drain().Single();
    StringAssert.StartsWith("[AfterFeature] ExplicitHooks.ThrowingAfter", recorded.Steps[0].StepText);
}

[Test]
public void RunAfterFeatureAndRecord_BuildsAContainer_WithTheSameBaselineRegistrationsTheNormalPathHas()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2);
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(StepClockInjectingAfterFeatureHook).GetMethod(nameof(StepClockInjectingAfterFeatureHook.After)));
    StepClockInjectingAfterFeatureHook.Calls.Clear();

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
        Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
    ReportAccumulator.Drain();

    ScenarioRunner.RunPendingAfterFeatures();

    Assert.AreEqual(new[] { "resolved" }, StepClockInjectingAfterFeatureHook.Calls, "IStepClock must resolve on the backstop path, not just the normal one");
    CollectionAssert.IsEmpty(ReportAccumulator.Drain());
}
```

Add the fixture next to `ExplicitFeatureHooks`:

```csharp
class StepClockInjectingAfterFeatureHook
{
    public static List<string> Calls = new();
    private readonly IStepClock _clock;
    public StepClockInjectingAfterFeatureHook(IStepClock clock) => _clock = clock;
    public void After() => Calls.Add(_clock != null ? "resolved" : "null");
}
```

(`IStepClock` is already `using HamerSoft.Pickle.Editor.Execution.BuiltInSteps;` - add that using if this test file doesn't already have it.)

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "TestFinished_ForASuiteNode_|TestFinished_ForALeafNode_|RunAfterFeatureAndRecord_"`
Expected: FAIL - `TestFinished_ForASuiteNode_ForcesAStillPendingAfterFeature` fails because `TestFinished` doesn't check suite nodes yet; `RunAfterFeatureAndRecord_WhenNothingFailed_RecordsNothing` fails because a report entry is always recorded today; `RunAfterFeatureAndRecord_BuildsAContainer_...` fails because `IStepClock` doesn't resolve (no public constructor path - `StepClockInjectingAfterFeatureHook`'s constructor needs `IStepClock`, which isn't registered, so `ScenarioContainer.Resolve` tries to construct one fresh and fails since `IStepClock` is an interface).

- [ ] **Step 3: Implement**

In `GherkinSuiteAttribute.cs`'s `PickleFeatureRun` class, add:

```csharp
internal ScenarioContainer BuildScenarioContainer()
{
    var container = new ScenarioContainer(FeatureContainer);
    container.Register(Registry);
    container.Register<IStepClock>(new UnityStepClock());
    return container;
}
```

Change `PickleScenarioTestMethods.RunPickleScenario` to use it:

```csharp
public static IEnumerator RunPickleScenario(PickleFeatureRun feature, PickleScenarioCase scenarioCase)
{
    var registry = feature.Registry;
    var container = feature.BuildScenarioContainer();
    return ScenarioRunner.Run(scenarioCase, feature.FeatureName, registry, container, feature.Hooks, feature);
}
```

In `ScenarioRunner.cs`'s `RunAfterFeatureAndRecord`, replace `var container = new ScenarioContainer(feature.FeatureContainer);` with `var container = feature.BuildScenarioContainer();`, and change the final `finally` block so it only records when there's something to say:

```csharp
finally
{
    if (!finished)
        stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX, false, AfterHooksCutShortText));

    if (stepResults.Count > 0)
    {
        ReportAccumulator.Record(new PickleScenarioResult
        {
            FeatureName = feature.FeatureName,
            ScenarioTestName = "[AfterFeature, forced at run end]",
            Steps = stepResults
        });
    }
}
```

In `PrettyReportCallbacks.cs`, change `Callbacks.TestFinished` to:

```csharp
public void TestFinished(ITestResultAdaptor result)
{
    // Finish off this test's scenario straight away if it was abandoned (e.g. a timeout).
    ScenarioRunner.RunPendingCleanupFor(result?.Test?.FullName);

    // A feature's suite node finishing (bracketing exactly its actually-selected children, filter-correct
    // by construction - verified empirically, see the spec's Addendum) is the earliest point we can know
    // "every scenario of this feature that was ever going to run has now finished" - catch any feature
    // still pending (because a filter made the normal path's ScheduledCount wrong) right here, instead of
    // only at the very end of the whole run.
    if (result?.Test?.IsSuite == true && PickleFeatureRun.FeatureSuitesByFullName.ContainsKey(result.Test.FullName))
        ScenarioRunner.RunPendingAfterFeatures();
}
```

Also correct the now-stale XML doc on `ComputeScheduledFeatureCounts` (it currently claims `testsToRun` is "already filtered," which the spec's Addendum establishes is false) - update it to describe `ScheduledCount` as the preferred-path count that happens to be correct for an unfiltered run and is otherwise caught by the new `TestFinished` trigger, matching the spec's Addendum wording. Leave `RunStarted`/`ComputeScheduledFeatureCounts` themselves unchanged - they still correctly handle the common unfiltered case, which is why this task doesn't remove them.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `PrettyReportCallbacksTests` and `ScenarioRunnerTests` fixtures with no filter to confirm no regression, on both runtimes:
- Mono: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode`
- CoreCLR: `unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode`

Then, as a real-world sanity check beyond the unit tests (this is the exact scenario the final review flagged as unverified in practice): write a temporary `.feature` file with 2+ scenarios tagged so one is filterable (e.g. `@smoke` on one scenario only), add a `[BeforeFeature]`/`[AfterFeature]` pair that logs to a file, run `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <the tagged scenario's category/name>` so only one of the feature's scenarios actually runs, and confirm from the log that `AfterFeature` fired exactly once, promptly (not needing `RunFinished` to have been reached via some separate unrelated feature already proven to finish first). Delete the temporary feature file and hook class afterward - this is a manual verification step, not a permanent test.

Expected: PASS, plus the manual check confirms `AfterFeature` firing under a real filtered run.

- [ ] **Step 5: Commit**

```bash
git add Editor/Reporting/PrettyReportCallbacks.cs Editor/Execution/ScenarioRunner.cs Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Reporting/PrettyReportCallbacksTests.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "fix: fire AfterFeature correctly under filtered runs; harden the backstop's container and reporting"
```

- [ ] **Step 6: Update the spec, ADR, and architecture doc**

The spec's Addendum (already written, see `docs/superpowers/specs/2026-11-18-feature-scoped-hooks-design.md`) documents this correction. Update `docs/adr/0017-feature-scoped-hooks.md`'s Decision/Consequences to describe the corrected mechanism (suite-level `TestFinished` as the filter-correct trigger, `BuildScenarioContainer` as the shared baseline, no-op-when-nothing-happened reporting) instead of the superseded `RunStarted`-counts-the-filtered-tree description, and amend `docs/ARCHITECTURE.md`'s `PrettyReportCallbacks`/Reporting paragraph the same way. Commit alongside Step 5 or as its own small docs commit.

```bash
git add docs/adr/0017-feature-scoped-hooks.md docs/ARCHITECTURE.md
git commit -m "docs: correct the feature-scoped-hooks ADR and architecture note for the filtering fix"
```
