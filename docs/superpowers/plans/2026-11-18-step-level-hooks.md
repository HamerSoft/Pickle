# BeforeStep/AfterStep Hooks Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let `[BeforeStep]`/`[AfterStep]` hook methods run around every individual step of a scenario (not just once per scenario), with `AfterStep` always running for the step it wraps - whether that step passed, failed, or never ran because its own `BeforeStep` hook failed - and a `ScenarioContainer`-resolvable `IStepContext` telling a hook (or step) which step is current and how it turned out.

**Architecture:** `HookRegistry` grows two more hook pairs (`_beforeSteps`/`_afterSteps`, reusing the existing `HookEntry` struct, `Matches`/`NormalizeTags`, and `RunAndRethrow`/`RunHooks`) rather than a second registry. `ScenarioRunner.Run`'s per-step loop is restructured once into a straight-line sequence per iteration - reset the step context, run `BeforeStep` (skip the step's own action on failure), run the step (unless `BeforeStep` already failed), run `AfterStep` unconditionally, then break if anything failed - so `AfterStep` has exactly one call site regardless of which of the three sources failed. A new `IStepContext` interface, backed by a `PickleStepContext` instance constructed once per scenario and registered into the `ScenarioContainer`, is mutated in place by `ScenarioRunner` before/after each step, the same constructor-injection mechanism `EventuallySteps` already uses for `IStepClock`.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Execution`/`Editor.Discovery` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-17-step-level-hooks-design.md`

## Global Constraints

- A `[BeforeStep]`/`[AfterStep]` hook method takes **no parameters** (matching every existing Pickle hook) - it learns the current step and outcome through the injectable `IStepContext`, never a method argument.
- `[BeforeStep]`/`[AfterStep]` are tag-scoped exactly like `[BeforeScenario]`/`[AfterScenario]` (ADR 0014): OR semantics over a tag list, matched against the running scenario's tags (`PickleScenarioCase.Tags`) - no separate per-step targeting mechanism.
- `BeforeStep` hooks stop at the first failure (`stopAtFirstFailure: true`, matching `BeforeScenario`); `AfterStep` hooks all run regardless (`stopAtFirstFailure: false`, matching `AfterScenario`) - both reuse `HookRegistry.RunAndRethrow`/`RunHooks` exactly as they stand today, unmodified.
- No change to `BeforeScenario`/`AfterScenario`'s own behavior or signatures.
- No new reporting format - step-hook failures go into the existing `PickleStepResult`/`ReportAccumulator` pipeline, with the exact prefixes fixed below.
- No interaction with the built-in `Eventually` step - `Editor/Execution/BuiltInSteps/EventuallySteps.cs` is not touched by this plan; `Eventually` never goes through `ScenarioRunner.Run`'s per-step loop, so `BeforeStep`/`AfterStep` naturally fire once around the outer `"eventually X within N seconds"` step, never per retry.
- `IStepContext` is mutated in place: one `PickleStepContext` instance per scenario, registered via `container.Register<IStepContext>(stepContext)` once, before the per-step loop starts; its `Step`/`Passed`/`Failure` are updated by `ScenarioRunner` at the top of each iteration (reset) and once that step's outcome is known - never re-resolved or re-constructed. Its XML doc must state it is safe to read only synchronously or from within the hook/step's own pumped `IEnumerator`, never from a stashed reference read later (an event handler, a delayed callback, a `Task` continuation).
- The abandoned-scenario `Cleanup()` path (pending-cleanup machinery in `ScenarioRunner.cs`) is untouched - it has no notion of "mid-step," so `AfterStep` does not run for whatever step was in flight when a scenario is abandoned.
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001 - a single-runtime run is not a complete verification.
- New ADR: `docs/adr/0016-step-level-hooks.md`, referencing the spec (Task 3).

## Review Focus

- **A `[BeforeStep]` hook that throws** must skip the step's own action entirely (never matched or invoked) while `[AfterStep]` still runs for it, with exactly one report entry keyed by the step's own text (`StepText = step.Text`, `FailureMessage = "[BeforeStep] Type.Method: message"`) - not a separate hook-only entry with no step text. Owned by Task 2.
- **An `[AfterStep]` hook that throws after a step that itself passed** must turn the whole scenario into a failure, recorded as a *second*, separate report entry naming both the hook and the step it ran after - an after-hook is not a side channel incapable of affecting the result. Owned by Task 2.
- **An `[AfterStep]` hook that throws after the step itself already failed** must not replace the step's own failure as what gets rethrown (first failure wins, matching `AfterScenario`'s existing precedence) - but the `[AfterStep]` failure is still recorded as its own, second entry. Owned by Task 2.
- **`IStepContext.Step`/`Passed`/`Failure` must be reset at the top of every step**, so a hook or step class reading it mid-scenario never sees a stale value left over from a previous step - checked across a multi-step scenario, not just a one-step one. Owned by Task 2.
- **A tag-scoped `[BeforeStep]`/`[AfterStep]` hook** must be matched against the *scenario's* tags (`PickleScenarioCase.Tags`), exactly like `[BeforeScenario]`/`[AfterScenario]` - an untagged step hook always runs; a tagged one only when the running scenario carries a matching tag. Owned by Task 1 (registry-level) and Task 2 (integration-level).

---

### Task 1: `HookRegistry` grows `BeforeStep`/`AfterStep` hook pairs

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs`
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Produces:
  - `BeforeStepAttribute(params string[] tags)` / `AfterStepAttribute(params string[] tags)`, each exposing `IReadOnlyList<string> Tags` (via `HookRegistry.NormalizeTags`), same shape as `BeforeScenarioAttribute`/`AfterScenarioAttribute`.
  - `HookRegistry.AddBeforeStep(MethodInfo method, IReadOnlyList<string> tags = null)` / `AddAfterStep(...)`.
  - `public IEnumerator RunBeforeStep(ScenarioContainer container, IReadOnlyList<string> scenarioTags = null)` / `RunAfterStep(...)`.
  - `internal IEnumerator RunBeforeStep(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)` / `RunAfterStep(...)` - `scenarioTags` required, not optional (Task 2's only caller).
- Consumes: existing `HookEntry`, `Matches`, `NormalizeTags`, `RunAndRethrow`, `RunHooks` - unchanged, reused as-is for the new lists.

- [ ] **Step 1: Write the failing tests**

In `HookRegistryTests.cs`, add two fixtures alongside the existing `FakeHooks`/`TaggedHooks`:

```csharp
[PickleIgnore]
class FakeStepHooks
{
    public static List<string> Calls = new();
    [BeforeStep] public void Before() => Calls.Add("before-step");
    [AfterStep] public void After() => Calls.Add("after-step");
}

[PickleIgnore]
class TaggedStepHooks
{
    public static List<string> Calls = new();
    [BeforeStep] public void Untagged() => Calls.Add("untagged");
    [BeforeStep("ui")] public void UiOnly() => Calls.Add("ui");
    [BeforeStep("ui", "smoke")] public void UiOrSmoke() => Calls.Add("ui-or-smoke");
    [BeforeStep("@needs-data")] public void NeedsDataOnly() => Calls.Add("needs-data");
}
```

```csharp
[Test]
public void RunBeforeStep_InvokesEveryBeforeStepMethod()
{
    FakeStepHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(FakeStepHooks));

    var e = registry.RunBeforeStep(new ScenarioContainer());
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "before-step" }, FakeStepHooks.Calls);
}

[Test]
public void RunAfterStep_RunsEveryAfterStepMethod_EvenWhenAnEarlierOneThrows()
{
    FakeStepHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.AddAfterStep(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingAfter)));
    registry.AddAfterStep(typeof(FakeStepHooks).GetMethod(nameof(FakeStepHooks.After)));

    var e = registry.RunAfterStep(new ScenarioContainer());
    Assert.Throws<System.InvalidOperationException>(() => { while (e.MoveNext()) { } });

    Assert.AreEqual(new[] { "after-step" }, FakeStepHooks.Calls, "a failing after-step hook must not stop the next one");
}

[Test]
public void RunBeforeStep_RethrowsAHooksOwnException_NotAReflectionWrapper()
{
    var registry = new HookRegistry();
    registry.AddBeforeStep(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingBefore)));

    var thrown = Assert.Throws<System.InvalidOperationException>(() =>
    {
        var e = registry.RunBeforeStep(new ScenarioContainer());
        while (e.MoveNext()) { }
    });
    Assert.AreEqual("before boom", thrown.Message);
}

[Test]
public void RunBeforeStep_WithScenarioTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect()
{
    TaggedStepHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(TaggedStepHooks));

    var e = registry.RunBeforeStep(new ScenarioContainer(), new[] { "ui" });
    while (e.MoveNext()) { }

    CollectionAssert.AreEquivalent(new[] { "untagged", "ui", "ui-or-smoke" }, TaggedStepHooks.Calls);
}

[Test]
public void RunBeforeStep_WithNoMatchingScenarioTags_OnlyRunsTheUntaggedHooks()
{
    TaggedStepHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(TaggedStepHooks));

    var e = registry.RunBeforeStep(new ScenarioContainer(), new[] { "other" });
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "untagged" }, TaggedStepHooks.Calls);
}

[Test]
public void BeforeStepAttribute_StripsALeadingAtFromItsTags()
{
    var method = typeof(TaggedStepHooks).GetMethod(nameof(TaggedStepHooks.NeedsDataOnly));
    var attribute = method.GetCustomAttribute<BeforeStepAttribute>();
    Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
}

[Test]
public void AfterStepAttribute_StripsALeadingAtFromItsTags()
{
    var attribute = new AfterStepAttribute("@needs-data");
    Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
}

[Test]
public void AddBeforeStep_WithExplicitTags_OnlyRunsWhenAScenarioTagMatches()
{
    FakeStepHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.AddBeforeStep(typeof(FakeStepHooks).GetMethod(nameof(FakeStepHooks.Before)), new[] { "ui" });

    var miss = registry.RunBeforeStep(new ScenarioContainer(), new[] { "other" });
    while (miss.MoveNext()) { }
    Assert.IsEmpty(FakeStepHooks.Calls);

    var hit = registry.RunBeforeStep(new ScenarioContainer(), new[] { "ui" });
    while (hit.MoveNext()) { }
    Assert.AreEqual(new[] { "before-step" }, FakeStepHooks.Calls);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "FakeStepHooks|TaggedStepHooks|RunBeforeStep_|RunAfterStep_|BeforeStepAttribute_|AfterStepAttribute_|AddBeforeStep_"`
Expected: FAIL to compile (`BeforeStepAttribute`/`AfterStepAttribute`, `AddBeforeStep`/`AddAfterStep`, `RunBeforeStep`/`RunAfterStep` don't exist yet).

- [ ] **Step 3: Implement in `HookRegistry.cs`**

Add, next to `BeforeScenarioAttribute`/`AfterScenarioAttribute`:

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeStepAttribute : Attribute
{
    public IReadOnlyList<string> Tags { get; }
    public BeforeStepAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
}

[AttributeUsage(AttributeTargets.Method)]
public class AfterStepAttribute : Attribute
{
    public IReadOnlyList<string> Tags { get; }
    public AfterStepAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
}
```

In `HookRegistry`, add `_beforeSteps`/`_afterSteps` fields (`private readonly List<HookEntry>`, same as `_beforeHooks`/`_afterHooks`). In `ScanMethod`, add two more `GetCustomAttribute<BeforeStepAttribute>(inherit: false)`/`GetCustomAttribute<AfterStepAttribute>(inherit: false)` checks, each adding to the corresponding list - same shape as the existing `before`/`after` checks. Add `AddBeforeStep`/`AddAfterStep` (mirroring `AddBeforeScenario`/`AddAfterScenario` exactly, operating on `_beforeSteps`/`_afterSteps`). Add the public `RunBeforeStep`/`RunAfterStep` and internal 3-argument overloads (mirroring `RunBeforeScenario`/`RunAfterScenario` exactly: `RunAndRethrow(_beforeSteps, ...)` with `stopAtFirstFailure: true` for before, `RunAndRethrow(_afterSteps, ...)`/`RunHooks(_afterSteps, ...)` with `stopAtFirstFailure: false` for after). `RunAndRethrow`/`RunHooks`/`Matches`/`NormalizeTags` are not touched - they already operate on `List<HookEntry>` generically.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `HookRegistryTests` fixture with no filter to confirm no regression. Repeat both against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: HookRegistry gains BeforeStep/AfterStep hook pairs"
```

---

### Task 2: `IStepContext` and the restructured per-step loop in `ScenarioRunner`

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `HookRegistry.RunBeforeStep`/`RunAfterStep` (internal, 3-argument, from Task 1); `ScenarioContainer.Register<T>`/`Resolve` (existing, unchanged).
- Produces: `public interface IStepContext { PickleStep Step { get; } bool? Passed { get; } Exception Failure { get; } }`, top-level in `ScenarioRunner.cs` (same file/namespace pattern as `HookFailure` in `HookRegistry.cs`). A `private sealed class PickleStepContext : IStepContext` nested inside `ScenarioRunner`, with settable properties, constructed and mutated only here - no other task references it directly.

- [ ] **Step 1: Write the failing tests**

In `ScenarioRunnerTests.cs`, add to the `[SetUp]` method's existing clears (`ExplicitHooks.Calls.Clear(); RecordingSteps.Calls.Clear();`): `ExplicitStepHooks.Calls.Clear(); ContextRecordingHooks.Log.Clear();`. Add two fixtures alongside `ExplicitHooks`:

```csharp
class ExplicitStepHooks
{
    public static List<string> Calls = new();
    public void ThrowingBeforeStep() => throw new InvalidOperationException("before-step boom");
    public void ThrowingAfterStep() => throw new InvalidOperationException("after-step boom");
    public void RecordingBeforeStep() => Calls.Add("before-step");
    public void RecordingAfterStep() => Calls.Add("after-step");
}

/// <summary>Constructor-injects IStepContext exactly like EventuallySteps does with IStepClock, to pin what a step hook observes.</summary>
class ContextRecordingHooks
{
    public static List<string> Log = new();
    private readonly IStepContext _context;
    public ContextRecordingHooks(IStepContext context) => _context = context;
    public void BeforeStep() => Log.Add($"before|{_context.Step.Text}|{_context.Passed}");
    public void AfterStep() => Log.Add($"after|{_context.Step.Text}|{_context.Passed}|{_context.Failure?.Message}");
}
```

```csharp
[Test]
public void Run_WhenABeforeStepHookThrows_SkipsTheStepAction_RecordsItKeyedByTheStepText_AndStillRunsAfterStep()
{
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
    var hooks = new HookRegistry();
    hooks.AddBeforeStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.ThrowingBeforeStep)));
    hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingAfterStep)));

    var thrown = Assert.Throws<InvalidOperationException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

    Assert.AreEqual("before-step boom", thrown.Message);
    CollectionAssert.IsEmpty(RecordingSteps.Calls, "the step's own action must never run");
    Assert.AreEqual(new[] { "after-step" }, ExplicitStepHooks.Calls);
    var recorded = ReportAccumulator.Drain().Single();
    Assert.AreEqual(1, recorded.Steps.Count);
    Assert.AreEqual("step one", recorded.Steps[0].StepText);
    Assert.IsFalse(recorded.Steps[0].Passed);
    StringAssert.StartsWith("[BeforeStep] ExplicitStepHooks.ThrowingBeforeStep: before-step boom", recorded.Steps[0].FailureMessage);
}

[Test]
public void Run_WhenAnAfterStepHookThrowsOnAPassingStep_TheScenarioFails_WithASeparateReportEntry()
{
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
    var hooks = new HookRegistry();
    hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.ThrowingAfterStep)));

    var thrown = Assert.Throws<InvalidOperationException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

    Assert.AreEqual("after-step boom", thrown.Message);
    var recorded = ReportAccumulator.Drain().Single();
    Assert.IsFalse(recorded.Passed);
    Assert.AreEqual("step one", recorded.Steps[0].StepText);
    Assert.IsTrue(recorded.Steps[0].Passed);
    StringAssert.StartsWith("[AfterStep] ExplicitStepHooks.ThrowingAfterStep (after: step one)", recorded.Steps[1].StepText);
    Assert.AreEqual("after-step boom", recorded.Steps[1].FailureMessage);
}

[Test]
public void Run_WhenAnAfterStepHookThrowsAfterTheStepItselfFailed_TheStepFailureIsWhatSurfaces_AndBothAreRecorded()
{
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
    var hooks = new HookRegistry();
    hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.ThrowingAfterStep)));

    var thrown = Assert.Throws<AssertionException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

    Assert.AreEqual("boom", thrown.Message);
    var recorded = ReportAccumulator.Drain().Single();
    Assert.AreEqual("step three fails", recorded.Steps[0].StepText);
    Assert.IsFalse(recorded.Steps[0].Passed);
    StringAssert.StartsWith("[AfterStep] ExplicitStepHooks.ThrowingAfterStep (after: step three fails)", recorded.Steps[1].StepText);
    Assert.AreEqual("after-step boom", recorded.Steps[1].FailureMessage);
}

[Test]
public void Run_RunsBeforeStepAndAfterStepHooksAroundEveryStep_InOrder()
{
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step two waits a frame") });
    var hooks = new HookRegistry();
    hooks.AddBeforeStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingBeforeStep)));
    hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingAfterStep)));

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

    Assert.AreEqual(new[] { "before-step", "after-step", "before-step", "after-step" }, ExplicitStepHooks.Calls);
    Assert.AreEqual(new[] { "one", "two-start", "two-end" }, RecordingSteps.Calls);
    Assert.IsTrue(ReportAccumulator.Drain().Single().Passed);
}

[Test]
public void Run_StepHooks_AreScopedByTheScenariosTags_LikeScenarioHooks()
{
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui" });
    var hooks = new HookRegistry();
    hooks.AddBeforeStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingBeforeStep)), new[] { "ui" });
    hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingAfterStep)), new[] { "smoke" });

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

    Assert.AreEqual(new[] { "before-step" }, ExplicitStepHooks.Calls);
}

[Test]
public void Run_IStepContext_ReflectsTheCurrentStepsTextAndOutcome_AndIsResetBetweenSteps()
{
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step three fails") });
    var hooks = new HookRegistry();
    hooks.AddBeforeStep(typeof(ContextRecordingHooks).GetMethod(nameof(ContextRecordingHooks.BeforeStep)));
    hooks.AddAfterStep(typeof(ContextRecordingHooks).GetMethod(nameof(ContextRecordingHooks.AfterStep)));

    Assert.Throws<AssertionException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

    Assert.AreEqual(new[]
    {
        "before|step one|",
        "after|step one|True|",
        "before|step three fails|",
        "after|step three fails|False|boom",
    }, ContextRecordingHooks.Log);
    ReportAccumulator.Drain();
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Run_WhenABeforeStepHookThrows|Run_WhenAnAfterStepHookThrows|Run_RunsBeforeStepAndAfterStepHooksAroundEveryStep|Run_StepHooks_AreScopedByTheScenariosTags|Run_IStepContext_"`
Expected: FAIL - `ContextRecordingHooks` fails to compile (`IStepContext` does not exist yet); the others fail at runtime (`ScenarioRunner.Run` never calls `RunBeforeStep`/`RunAfterStep` yet, so `ExplicitStepHooks.Calls` stays empty and no step is ever skipped).

- [ ] **Step 3: Implement in `ScenarioRunner.cs`**

Add `using HamerSoft.Pickle.Editor.Parsing;` (for `PickleStep`, used by `IStepContext.Step` below - every other type here is already in scope).

Add, top-level in the file (same pattern as `BeforeScenarioAttribute`/`HookFailure` in `HookRegistry.cs`):

```csharp
/// <summary>
/// What the currently running step is and how it turned out - resolvable via <see cref="ScenarioContainer"/>
/// constructor injection the same way <see cref="BuiltInSteps.IStepClock"/> is. <see cref="ScenarioRunner"/>
/// mutates the same instance in place before and after each step, so a <c>[BeforeStep]</c>/<c>[AfterStep]</c>
/// hook or a step class holding an injected reference always sees the current step's state - but only for a
/// synchronous read, or a read from within the hook/step's own pumped <see cref="IEnumerator"/>. A reference
/// stashed and read later from outside that pump chain (an event handler, a delayed callback, a <c>Task</c>
/// continuation) may by then reflect a later step, with no way to tell.
/// </summary>
public interface IStepContext
{
    /// <summary>The step currently running (or that just ran, inside an <c>[AfterStep]</c> hook).</summary>
    PickleStep Step { get; }

    /// <summary><c>null</c> until this step's outcome is known; then whether it passed.</summary>
    bool? Passed { get; }

    /// <summary>The step's (or its failing <c>[BeforeStep]</c> hook's) exception, when <see cref="Passed"/> is <c>false</c>; otherwise <c>null</c>.</summary>
    Exception Failure { get; }
}
```

Inside the `ScenarioRunner` static class, add:

```csharp
private sealed class PickleStepContext : IStepContext
{
    public PickleStep Step { get; set; }
    public bool? Passed { get; set; }
    public Exception Failure { get; set; }
}

private const string BEFORE_STEP_HOOK_PREFIX = "[BeforeStep] ";
private const string AFTER_STEP_HOOK_PREFIX = "[AfterStep] ";
```

Replace the `else { foreach (var step in scenarioCase.Steps) { ... } }` block (today's per-step loop, `ScenarioRunner.cs:184-231`) with:

```csharp
else
{
    var stepContext = new PickleStepContext();
    container.Register<IStepContext>(stepContext);

    foreach (var step in scenarioCase.Steps)
    {
        if (PickleDiagnostics.Enabled)
        {
            Debug.Log($"[Pickle] Step: {step.Text}");
        }

        stepContext.Step = step;
        stepContext.Passed = null;
        stepContext.Failure = null;

        Exception stepOutcomeFailure = null;

        var beforeStepFailures = new List<HookFailure>();
        var beforeStep = hooks.RunBeforeStep(container, scenarioCase.Tags, beforeStepFailures);
        try
        {
            while (beforeStep.MoveNext())
                yield return beforeStep.Current;
        }
        finally
        {
            (beforeStep as IDisposable)?.Dispose();
        }

        if (beforeStepFailures.Count > 0)
        {
            var f = beforeStepFailures[0];
            stepOutcomeFailure = f.Exception;
            stepResults.Add(new PickleStepResult(step.Text, false,
                $"{BEFORE_STEP_HOOK_PREFIX}{f.HookName}: {f.Exception.Message}"));
        }
        else
        {
            IEnumerator routine;
            try
            {
                var binding = registry.Match(step.Text);
                var args = ArgumentExtractor.Extract(binding, step);
                var instance = binding.Method.IsStatic ? null : container.Resolve(binding.DeclaringType);
                routine = CoroutineRunner.Invoke(binding.Method, instance, args) as IEnumerator;
            }
            catch (Exception e)
            {
                stepOutcomeFailure = CoroutineRunner.Unwrap(e);
                if (stepOutcomeFailure is PickleMissingStepException missing)
                    missing.Snippet = MissingStepSnippetGenerator.Generate(step.Keyword, step.Text);
                routine = null;
            }

            if (stepOutcomeFailure == null && routine != null)
            {
                Exception stepFailure = null;
                var pump = CoroutineRunner.Run(routine, e => stepFailure = e);
                try
                {
                    while (pump.MoveNext())
                        yield return pump.Current;
                }
                finally
                {
                    (pump as IDisposable)?.Dispose();
                }

                stepOutcomeFailure = stepFailure;
            }

            stepResults.Add(new PickleStepResult(step.Text, stepOutcomeFailure == null, stepOutcomeFailure?.Message));
        }

        stepContext.Passed = stepOutcomeFailure == null;
        stepContext.Failure = stepOutcomeFailure;
        failure = stepOutcomeFailure;

        var afterStepFailures = new List<HookFailure>();
        var afterStep = hooks.RunAfterStep(container, scenarioCase.Tags, afterStepFailures);
        try
        {
            while (afterStep.MoveNext())
                yield return afterStep.Current;
        }
        finally
        {
            (afterStep as IDisposable)?.Dispose();
        }

        foreach (var f in afterStepFailures)
        {
            stepResults.Add(new PickleStepResult($"{AFTER_STEP_HOOK_PREFIX}{f.HookName} (after: {step.Text})",
                false, f.Exception.Message));
            if (failure == null)
                failure = f.Exception;
        }

        if (failure != null)
            break;
    }
}
```

This is a straight-line restructuring of the existing body (no change to the scenario-level `beforeFailures`/`afterFailures` gating around it): `failure` is the same outer variable the rest of `Run` already rethrows at the end.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2. Then run the full `ScenarioRunnerTests`, `HookRegistryTests`, and `EventuallyStepsTests` fixtures with no filter to confirm no regression (`EventuallyStepsTests` pins the Non-goal: nothing here touches `EventuallySteps.cs`, so its behavior must be unchanged). Repeat all of it against the CoreCLR editor.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: BeforeStep/AfterStep hooks run around every step, via IStepContext"
```

---

### Task 3: ADR and architecture docs

**Files:**
- Create: `docs/adr/0016-step-level-hooks.md`
- Modify: `docs/adr/README.md` (add the row to the index table)
- Modify: `docs/ARCHITECTURE.md` (the `HookRegistry`/`ScenarioRunner.Run` bullets)

No new tests - this task documents the decision Tasks 1-2 already implemented and verified.

- [ ] **Step 1: Write `docs/adr/0016-step-level-hooks.md`**

Follow the existing four-part format (see `docs/adr/0014-tag-scoped-hooks.md`): **Context** (the "duplicate logging into every step" pain point from the board card and spec's Intent section), **Decision** (summarize this plan's spec: `HookRegistry` grows `_beforeSteps`/`_afterSteps` instead of a second registry; parameterless hooks learn the step via injectable `IStepContext`, not method parameters; tag-scoped by the scenario's tags, same mechanism as `[BeforeScenario]`/`[AfterScenario]`; `AfterStep` always runs for its step, including after a `BeforeStep` failure; the per-step loop was restructured into one straight-line sequence so `AfterStep` has exactly one call site; report-entry format for both hook kinds), **Consequences** (existing scenarios with no step hooks are unaffected; a `BeforeStep` failure skips the step's own action; an `AfterStep` failure can turn an otherwise-passing scenario into a failure; `Eventually` is explicitly excluded - the hooks fire once around the outer step, never per retry; `IStepContext` is safe only for a synchronous/pumped read, never a stashed one), **References** (the spec at `docs/superpowers/specs/2026-11-17-step-level-hooks-design.md` and the board card at `Pickle/boards/backlog/in-progress/add-before-step-and-after-step-hooks.md`).

- [ ] **Step 2: Add the row to `docs/adr/README.md`'s index table**

`| [0016](0016-step-level-hooks.md) | BeforeStep/AfterStep hooks | Accepted |`

- [ ] **Step 3: Update `docs/ARCHITECTURE.md`**

Amend the `HookRegistry` bullet to add that it also scans for `[BeforeStep]`/`[AfterStep]` methods, tag-scoped the same way, with `AfterStep` always running regardless of `BeforeStep`/`AfterStep` stop-at-first-failure semantics mirroring `BeforeScenario`/`AfterScenario`. Amend the `ScenarioRunner.Run` bullet to note the per-step loop now runs `BeforeStep`/`AfterStep` around each step (skipping the step's own action on a `BeforeStep` failure), and that the current step and its outcome are exposed to any hook or step class via the new, constructor-injectable `IStepContext`.

- [ ] **Step 4: Commit**

```bash
git add docs/adr/0016-step-level-hooks.md docs/adr/README.md docs/ARCHITECTURE.md
git commit -m "docs: record the step-level-hooks ADR and update the hooks architecture note"
```
