# Group 4 - Hook System Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close all four `group-4-hook-system` backlog cards in one branch/PR: an `Order` property on every hook attribute, a new `IScenarioContext` resolvable the way `IStepContext` already is, a small `and`/`or`/`not`/parens tag-expression grammar used by both tag-scoped hooks and scenario filtering, and a new `[BeforeTestRun]`/`[AfterTestRun]` hook tier backed by a first-class `RunContainer` DI tier.

**Architecture:** `HookRegistry`'s `HookEntry` struct grows `Order` (sorted, stably, before/alongside the existing tag match) and a precompiled `CompiledExpression` predicate (parsed eagerly at scan time by a new `TagExpression` parser, reused unchanged by a new static `PickleTagFilter` for scenario filtering in `GherkinSuiteAttribute`). `ScenarioRunner` gains `IScenarioContext`/`PickleScenarioContext` (registered and mutated the same way `IStepContext` already is) and two new static entry points, `RunBeforeTestRun`/`RunAfterTestRun`, called from `PrettyReportCallbacks.RunStarted`/`RunFinished` against a new `RunContainer` DI tier that `FeatureContainer` now falls back to.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Execution`/`Editor.Discovery`/`Editor.Reporting` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md`

## Global Constraints

- `HookEntry` stays a `readonly struct`. A hook's compiled tag-expression predicate is computed **eagerly**, at scan time, into a new field set once at construction - never parsed lazily, never mutated after the entry is added to a list.
- A hook attribute with both a non-empty `Tags` list and a non-null `Expression` is **logged via `Debug.LogError` and skipped entirely** (not registered as a hook at all) - never thrown from inside the attribute's own constructor (that would risk aborting the whole assembly scan for one bad hook, the exact blast-radius ADR 0015 already rejected once).
- `RunHooks`' existing per-tier lists (`_beforeHooks`, `_afterSteps`, ...) are sorted by `Order` (ascending, via `OrderBy`, which is a stable sort in .NET - ties keep today's discovery order) before/independent of tag matching; ordering never crosses tiers.
- `PickleTagFilter` is **CI/CLI-only** in this plan: a `PICKLE_TAG_FILTER` environment variable (read lazily, once) or a settable static property. No Feature File Browser or Test Runner UI change - that is the separate, already-created `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` card, explicitly out of scope here.
- A scenario `PickleTagFilter` excludes is **never added to the generated suite at all** (not `[Ignore]`d, no NUnit property) - `run.ScenarioTestNames` and the suite simply never see it.
- `[BeforeTestRun]`/`[AfterTestRun]` hooks that return `IEnumerator` are **always** run bounded/synchronous via `CoroutineRunner.RunSynchronously` - `PrettyReportCallbacks.RunStarted`/`RunFinished` are synchronous `void` callbacks with no live coroutine pump, so these two hook tiers never get real frames, unlike every other tier's normal path.
- `RunContainer` never auto-constructs anything - `Register<T>`/internal `TryResolve` only, mirroring `FeatureContainer` exactly.
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.
- New test fixture type names must be unique across the whole `HamerSoft.Pickle.Tests.Editor.Execution` namespace (shared by `HookRegistryTests.cs`, `ScenarioRunnerTests.cs`, `GherkinSuiteAttributeTests.cs`, and this plan's new `TagExpressionTests.cs`) and `HamerSoft.Pickle.Tests.Editor.Reporting` (`PrettyReportCallbacksTests.cs`) - do not reuse `FakeHooks`, `TaggedHooks`, `HooksWithADisabledMethod`, `HooksWithADisabledClass`, `FakeStepHooks`, `TaggedStepHooks`, `RecordingSteps`, `Nested`, `ExplicitHooks`, `ExplicitFeatureHooks`, `StepClockInjectingAfterFeatureHook`, `StepContextInjectingAfterFeatureHook`, `FeatureContainerRegisteringHook`, `ExplicitStepHooks`, `ContextRecordingHooks`, `MixedScopeHooks`, `FakeTestAdaptor`, `FakeTestResultAdaptor`, all already declared there.
- Per this project's convention, **never hand-author a `.meta` file** - only Unity's own asset import generates one correctly. `Pickle/boards/backlog/todo/expose-tag-expressions-in-the-feature-file-browser-test-runner-ui.md` (created while scoping this plan) has no `.meta` yet; it will appear on disk the first time any task's `unity test` run opens/refreshes the project. Check `git status` before each task's commit and include it opportunistically in whichever commit happens to run after that point - do not force or fake one.

## Review Focus

- **Two `[BeforeTestRun]` hooks in two different Pickle test assemblies in the same run both fire once each**, not a single global firing shared across the whole run - easy to assume "once per run" means globally-once-across-everything. Owned by Task 7.
- **A `[BeforeTestRun]`/`[AfterTestRun]` hook that `yield return null`s expecting a real frame** never gets one - always bounded/cut short, unlike `[BeforeFeature]`/`[AfterScenario]`'s normal path. Owned by Task 7.
- **A hook attribute with both `Tags` and `Expression` set** must be logged and skipped outright, not silently resolved by picking one - a typo'd "upgrade" from `Tags` to `Expression` must not quietly keep the old OR-tags behavior with no explanation. Owned by Task 4.
- **A feature where `PickleTagFilter` excludes some but not all scenarios** must still get a correct `[BeforeFeature]`/`[AfterFeature]` firing (not pending forever, not double-fired) - `run.ScenarioTestNames`/`ScheduledCount` must reflect only the scenarios actually built, not the feature's full, pre-filter scenario count. Owned by Task 5.
- **A mixed-scope hook class injecting `IScenarioContext` on the forced/backstop `AfterFeature` path** (`RunAfterFeatureAndRecord`) must resolve, not throw - ADR 0017 already calls that path "the common case under any filter," and Task 5's own filtering makes filtered runs more common, not less. Owned by Task 2.

---

### Task 1: Hook ordering (`Order` on every existing hook attribute)

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs` (all six existing attributes, `HookEntry`, `ScanMethod`, the six `Add*` overloads, `RunHooks`)
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `BeforeScenarioAttribute`/`AfterScenarioAttribute`/`BeforeStepAttribute`/`AfterStepAttribute`/`BeforeFeatureAttribute`/`AfterFeatureAttribute` each gain a settable `public int Order { get; set; }` (default `0`). `HookEntry` gains `public int Order { get; }`. Every `Add*` method gains an optional `int order = 0` trailing parameter. Later tasks (4, 7) extend `HookEntry`'s constructor further - keep `Order` as the constructor's last parameter so appending to it stays additive.

- [ ] **Step 1: Check in the scoping artifacts and write the failing test**

First, `git status` and commit anything already present from scoping this plan (the design doc and the new backlog card - see Global Constraints' `.meta` note; include `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui.md.meta` only if Unity has already generated it, otherwise leave it for a later task):

```bash
git add docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md \
        Pickle/boards/backlog/todo/expose-tag-expressions-in-the-feature-file-browser-test-runner-ui.md \
        Pickle/boards/backlog/todo/support-tag-expressions-for-hooks-and-filters.md
git commit -m "docs: add group-4 hook system design doc and a future tag-expression-UI card"
```

Then add to `HookRegistryTests.cs` (new, unique fixture):

```csharp
[PickleIgnore]
class OrderedHooks
{
    public static List<string> Calls = new();
    [BeforeScenario(Order = 2)] public void Second() => Calls.Add("second");
    [BeforeScenario(Order = 1)] public void First() => Calls.Add("first");
    [BeforeScenario] public void Default() => Calls.Add("default"); // Order defaults to 0
}
```

```csharp
[Test]
public void RunBeforeScenario_RunsHooksInOrderAscending_RegardlessOfDeclarationOrder()
{
    OrderedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(OrderedHooks));
    var e = registry.RunBeforeScenario(new ScenarioContainer());
    while (e.MoveNext()) { }
    Assert.AreEqual(new[] { "default", "first", "second" }, OrderedHooks.Calls);
}

[Test]
public void AddBeforeScenario_ExplicitOrderParameter_IsHonored()
{
    OrderedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.AddBeforeScenario(typeof(OrderedHooks).GetMethod(nameof(OrderedHooks.Second)), order: 1);
    registry.AddBeforeScenario(typeof(OrderedHooks).GetMethod(nameof(OrderedHooks.First)), order: 2);
    var e = registry.RunBeforeScenario(new ScenarioContainer());
    while (e.MoveNext()) { }
    Assert.AreEqual(new[] { "second", "first" }, OrderedHooks.Calls); // Second has order:1, runs first
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "RunBeforeScenario_RunsHooksInOrderAscending_RegardlessOfDeclarationOrder|AddBeforeScenario_ExplicitOrderParameter_IsHonored"`
Expected: FAIL to compile (`Order`/the `order` parameter don't exist yet).

- [ ] **Step 3: Add `Order` to every hook attribute, `HookEntry`, `ScanMethod`, and every `Add*` overload**

Add `public int Order { get; set; }` to all six attribute classes (`BeforeScenarioAttribute`, `AfterScenarioAttribute`, `BeforeStepAttribute`, `AfterStepAttribute`, `BeforeFeatureAttribute`, `AfterFeatureAttribute`) - each a one-line addition alongside the existing `Tags` property.

Change `HookEntry` to:

```csharp
private readonly struct HookEntry
{
    public HookEntry(MethodInfo method, IReadOnlyList<string> tags, int order = 0)
    {
        Method = method;
        Tags = tags;
        Order = order;
    }

    public MethodInfo Method { get; }
    public IReadOnlyList<string> Tags { get; }
    public int Order { get; }
}
```

In `ScanMethod`, pass each attribute's `.Order` through, e.g. `_beforeHooks.Add(new HookEntry(method, before.Tags, before.Order));` (same change at all six call sites).

Add `int order = 0` as the trailing parameter to all six `Add*` methods (`AddBeforeScenario`, `AddAfterScenario`, `AddBeforeStep`, `AddAfterStep`, `AddBeforeFeature`, `AddAfterFeature`), passed straight into `new HookEntry(method, NormalizeTags(tags), order)`.

In `RunHooks`, change `foreach (var entry in hooks.ToArray())` to `foreach (var entry in hooks.ToArray().OrderBy(e => e.Order))` (add `using System.Linq;` if not already present - it is, for `.Any` elsewhere in this file).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `HookRegistryTests` fixture with no filter (confirms every existing untagged/default-order test's behavior is unchanged).
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: add Order to every hook attribute, run hooks ascending within each tier"
```

---

### Task 2: Scenario context (`IScenarioContext`)

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs` (new interface + `PickleScenarioContext`, registration in `Run` and `RunAfterFeatureAndRecord`, `Passed` set at both `RunAfterScenario` call sites)
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `PickleScenarioCase.TestName`/`.Tags` (existing).
- Produces: `public interface IScenarioContext { string Name { get; } IReadOnlyList<string> Tags { get; } bool? Passed { get; } }`, resolvable via `ScenarioContainer`/constructor injection from any hook tier for the running scenario.

- [ ] **Step 1: Write the failing tests**

Add to `ScenarioRunnerTests.cs` (new, unique fixture, mirroring `ContextRecordingHooks`' existing precedent for `IStepContext`):

```csharp
/// <summary>Constructor-injects IScenarioContext, mirroring ContextRecordingHooks' precedent for IStepContext.</summary>
class ScenarioContextRecordingHooks
{
    public static List<string> Log = new();
    private readonly IScenarioContext _context;
    public ScenarioContextRecordingHooks(IScenarioContext context) => _context = context;
    public void BeforeScenario() => Log.Add($"before|{_context.Name}|{string.Join(",", _context.Tags)}|{_context.Passed}");
    public void AfterScenario() => Log.Add($"after|{_context.Name}|{_context.Passed}");
}
```

```csharp
[Test]
public void Run_IScenarioContext_ReflectsNameTagsAndOutcome_AcrossBeforeAndAfterScenario()
{
    ScenarioContextRecordingHooks.Log.Clear();
    var hooks = new HookRegistry();
    hooks.AddBeforeScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.BeforeScenario)));
    hooks.AddAfterScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.AfterScenario)));
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui", "smoke" });
    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));
    Assert.AreEqual(new[] { "before|t|ui,smoke|", "after|t|True" }, ScenarioContextRecordingHooks.Log);
}

[Test]
public void Run_IScenarioContext_PassedIsFalse_WhenAStepFails()
{
    ScenarioContextRecordingHooks.Log.Clear();
    var hooks = new HookRegistry();
    hooks.AddAfterScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.AfterScenario)));
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
    Assert.Throws<AssertionException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));
    Assert.AreEqual(new[] { "after|t|False" }, ScenarioContextRecordingHooks.Log);
}

[Test]
public void RunPendingCleanup_IScenarioContext_PassedIsFalse_ForAnAbandonedScenario()
{
    ScenarioContextRecordingHooks.Log.Clear();
    var hooks = new HookRegistry();
    hooks.AddAfterScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.AfterScenario)));
    StartAndAbandon(hooks);
    ScenarioRunner.RunPendingCleanup();
    Assert.AreEqual(new[] { "after|abandoned|False" }, ScenarioContextRecordingHooks.Log);
}

[Test]
public void RunAfterFeatureAndRecord_BuildsAContainer_WithIScenarioContextRegisteredToo()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    feature.SetScheduledCount(2);
    var hooks = new HookRegistry();
    hooks.AddAfterFeature(typeof(ScenarioContextInjectingAfterFeatureHook).GetMethod(nameof(ScenarioContextInjectingAfterFeatureHook.After)));
    ScenarioContextInjectingAfterFeatureHook.Calls.Clear();

    RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
        Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
    ReportAccumulator.Drain();

    ScenarioRunner.RunPendingAfterFeatures();

    Assert.AreEqual(new[] { "resolved" }, ScenarioContextInjectingAfterFeatureHook.Calls,
        "IScenarioContext must resolve on the backstop path, not just the normal one");
}
```

Add the matching fixture (mirroring `StepContextInjectingAfterFeatureHook`'s existing precedent):

```csharp
class ScenarioContextInjectingAfterFeatureHook
{
    public static List<string> Calls = new();
    private readonly IScenarioContext _context;
    public ScenarioContextInjectingAfterFeatureHook(IScenarioContext context) => _context = context;
    public void After() => Calls.Add(_context != null ? "resolved" : "null");
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Run_IScenarioContext_ReflectsNameTagsAndOutcome_AcrossBeforeAndAfterScenario|Run_IScenarioContext_PassedIsFalse_WhenAStepFails|RunPendingCleanup_IScenarioContext_PassedIsFalse_ForAnAbandonedScenario|RunAfterFeatureAndRecord_BuildsAContainer_WithIScenarioContextRegisteredToo"`
Expected: FAIL to compile (`IScenarioContext` doesn't exist yet).

- [ ] **Step 3: Implement `IScenarioContext`/`PickleScenarioContext` in `ScenarioRunner.cs`**

Add, alongside the existing `IStepContext`:

```csharp
public interface IScenarioContext
{
    string Name { get; }
    IReadOnlyList<string> Tags { get; }
    /// null until the scenario's outcome is known - true inside a passing [AfterScenario], false inside
    /// a failing one, and still null inside every [BeforeScenario] hook. Same read-safety caveat as
    /// IStepContext: safe synchronously or from within the hook/step's own pumped IEnumerator only.
    bool? Passed { get; }
}
```

```csharp
private sealed class PickleScenarioContext : IScenarioContext
{
    public PickleScenarioContext(string name, IReadOnlyList<string> tags) { Name = name; Tags = tags; }
    public string Name { get; }
    public IReadOnlyList<string> Tags { get; }
    public bool? Passed { get; set; }
}
```

In `Run`, declare `PickleScenarioContext scenarioContext = null;` alongside the existing `stepResults`/`failure`/`afterHooksStarted`/`recorded` declarations (before `Cleanup()`'s definition, so `Cleanup()` can reference it). Then, right after the existing `container.Register<IStepContext>(stepContext);` line, add:

```csharp
scenarioContext = new PickleScenarioContext(scenarioCase.TestName, scenarioCase.Tags);
container.Register<IScenarioContext>(scenarioContext);
```

In `Cleanup()`, right before its `hooks.RunAfterScenario(...)` call, add `if (scenarioContext != null) scenarioContext.Passed = false;`.

Near the end of `Run`'s `try` block, right after `afterHooksStarted = true;` and before its own `hooks.RunAfterScenario(...)` call, add `if (scenarioContext != null) scenarioContext.Passed = failure == null;`.

In `RunAfterFeatureAndRecord`, right after its existing `container.Register<IStepContext>(new PickleStepContext());` line, add:

```csharp
container.Register<IScenarioContext>(new PickleScenarioContext("[AfterFeature, forced]", feature.FeatureTags));
```

(`Passed` stays `null` here - there is no one scenario this forced path is "for".)

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `ScenarioRunnerTests` fixture with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: add IScenarioContext, resolvable from any hook tier for the running scenario"
```

---

### Task 3: `TagExpression` - the `and`/`or`/`not`/parens grammar

**Files:**
- Create: `Editor/Execution/TagExpression.cs`
- Test: `Tests/Editor/Execution/TagExpressionTests.cs`

**Interfaces:**
- Consumes: `ScenarioStepListBuilder.StripTagPrefix(string)` (existing, internal to `Editor.Execution`).
- Produces: `public class PickleTagExpressionException : Exception` and `internal static class TagExpression` with `public static Func<IReadOnlyList<string>, bool> Parse(string expression)` - Tasks 4 and 5 both call this directly.

- [ ] **Step 1: Write the failing tests**

```csharp
using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class TagExpressionTests
    {
        static bool Eval(string expression, params string[] tags) => TagExpression.Parse(expression)(tags);

        [TestCase("ui", new[] { "ui" }, true)]
        [TestCase("ui", new[] { "smoke" }, false)]
        [TestCase("@ui", new[] { "ui" }, true)] // leading @ accepted and stripped, same as every other tag entry point
        public void Parse_ABareTag_MatchesExactly(string expression, string[] tags, bool expected) =>
            Assert.AreEqual(expected, Eval(expression, tags));

        [Test]
        public void Parse_And_RequiresBothTags()
        {
            Assert.IsTrue(Eval("@ui and @smoke", "ui", "smoke"));
            Assert.IsFalse(Eval("@ui and @smoke", "ui"));
        }

        [Test]
        public void Parse_Or_RequiresEitherTag()
        {
            Assert.IsTrue(Eval("@ui or @smoke", "smoke"));
            Assert.IsFalse(Eval("@ui or @smoke", "slow"));
        }

        [Test]
        public void Parse_Not_NegatesTheOperand()
        {
            Assert.IsTrue(Eval("not @slow", "ui"));
            Assert.IsFalse(Eval("not @slow", "slow"));
        }

        [Test]
        public void Parse_OrBindsLooserThanAnd_WithNoParens()
        {
            // "@a and @b or @c" means "(@a and @b) or @c", matching Cucumber's own precedence.
            Assert.IsTrue(Eval("@a and @b or @c", "c"));
            Assert.IsFalse(Eval("@a and @b or @c", "a"));
        }

        [Test]
        public void Parse_ParensOverridePrecedence()
        {
            Assert.IsTrue(Eval("@a and (@b or @c)", "a", "c"));
            Assert.IsFalse(Eval("@a and (@b or @c)", "a"));
        }

        [Test]
        public void Parse_KeywordsAreCaseInsensitive_TagsStayCaseSensitive()
        {
            Assert.IsTrue(Eval("@ui AND @smoke", "ui", "smoke"));
            Assert.IsFalse(Eval("@UI", "ui")); // the Cucumber tag-expression spec's own split: keywords only
        }

        [TestCase("@a and")]
        [TestCase("(@a")]
        [TestCase("")]
        [TestCase("@a @b")]
        public void Parse_MalformedExpression_ThrowsPickleTagExpressionExceptionNamingIt(string expression)
        {
            var ex = Assert.Throws<PickleTagExpressionException>(() => TagExpression.Parse(expression));
            StringAssert.Contains(expression, ex.Message);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "TagExpressionTests"`
Expected: FAIL to compile (`TagExpression`/`PickleTagExpressionException` don't exist yet).

- [ ] **Step 3: Implement `Editor/Execution/TagExpression.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace HamerSoft.Pickle.Editor.Execution
{
    public class PickleTagExpressionException : Exception
    {
        public PickleTagExpressionException(string message) : base(message) { }
    }

    internal static class TagExpression
    {
        // Grammar (Cucumber's own tag-expression precedence - or < and < not < parens/tag):
        //   or-expr   := and-expr ( "or" and-expr )*
        //   and-expr  := not-expr ( "and" not-expr )*
        //   not-expr  := "not"? primary
        //   primary   := "(" or-expr ")" | TAG
        // Tokenize first (split on whitespace and parens, keeping parens as their own tokens; "and"/"or"/"not"
        // matched case-insensitively against each token, everything else is a tag, @-stripped via
        // ScenarioStepListBuilder.StripTagPrefix). A malformed expression (unbalanced parens, a dangling
        // operator, no tokens at all, two tags with no operator between them) throws PickleTagExpressionException
        // naming the original expression string. Parse once into a tree of small closures (Func<IReadOnlyList<string>, bool>)
        // combined with &&/||/! - the returned Func is that root closure; nothing keeps the tree around after this returns.
        public static Func<IReadOnlyList<string>, bool> Parse(string expression)
        {
            throw new NotImplementedException();
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/TagExpression.cs Tests/Editor/Execution/TagExpressionTests.cs
git commit -m "feat: add TagExpression, a small and/or/not/parens tag-expression parser"
```

---

### Task 4: Tag expressions on hooks (`Expression` on every tag-scoped attribute)

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs` (`BeforeScenarioAttribute`/`AfterScenarioAttribute`/`BeforeStepAttribute`/`AfterStepAttribute`/`BeforeFeatureAttribute`/`AfterFeatureAttribute`, `HookEntry`, `ScanMethod`, the six `Add*` overloads, `Matches`)
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Consumes: `TagExpression.Parse(string)` (Task 3), `PickleTagExpressionException` (Task 3).
- Produces: all six tag-scoped attributes gain `public string Expression { get; set; }`. Every `Add*` overload gains a trailing `string expression = null` parameter.

- [ ] **Step 1: Write the failing tests**

```csharp
[PickleIgnore]
class ExpressionScopedHooks
{
    public static List<string> Calls = new();
    [BeforeScenario(Expression = "@ui and not @slow")] public void UiButNotSlow() => Calls.Add("ui-not-slow");
}

[PickleIgnore]
class ConflictingTagsAndExpressionHook
{
    public static List<string> Calls = new();
    [BeforeScenario("ui", Expression = "@ui")] public void Conflicting() => Calls.Add("conflicting");
}
```

```csharp
[Test]
public void RunBeforeScenario_ExpressionScopedHook_RunsOnlyWhenTheExpressionIsSatisfied()
{
    ExpressionScopedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(ExpressionScopedHooks));

    var matching = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
    while (matching.MoveNext()) { }
    Assert.AreEqual(new[] { "ui-not-slow" }, ExpressionScopedHooks.Calls);

    ExpressionScopedHooks.Calls.Clear();
    var nonMatching = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui", "slow" });
    while (nonMatching.MoveNext()) { }
    CollectionAssert.IsEmpty(ExpressionScopedHooks.Calls);
}

[Test]
public void ScanType_AHookWithBothTagsAndExpression_LogsAndIsNeverRegistered()
{
    ConflictingTagsAndExpressionHook.Calls.Clear();
    var registry = new HookRegistry();
    LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ConflictingTagsAndExpressionHook\\.Conflicting"));
    registry.ScanType(typeof(ConflictingTagsAndExpressionHook));

    var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
    while (e.MoveNext()) { }
    CollectionAssert.IsEmpty(ConflictingTagsAndExpressionHook.Calls, "a Tags+Expression conflict must never register the hook");
}

[Test]
public void AddBeforeScenario_ExplicitExpressionParameter_IsHonored()
{
    ExpressionScopedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.AddBeforeScenario(typeof(ExpressionScopedHooks).GetMethod(nameof(ExpressionScopedHooks.UiButNotSlow)),
        expression: "@ui and not @slow");
    var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
    while (e.MoveNext()) { }
    Assert.AreEqual(new[] { "ui-not-slow" }, ExpressionScopedHooks.Calls);
}
```

Add `using UnityEngine;` and `using UnityEngine.TestTools;` to the test file if not already present (for `LogAssert`/`LogType`).

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "RunBeforeScenario_ExpressionScopedHook_RunsOnlyWhenTheExpressionIsSatisfied|ScanType_AHookWithBothTagsAndExpression_LogsAndIsNeverRegistered|AddBeforeScenario_ExplicitExpressionParameter_IsHonored"`
Expected: FAIL to compile (`Expression`/the `expression` parameter don't exist yet).

- [ ] **Step 3: Add `Expression` to every tag-scoped attribute, `HookEntry`, `ScanMethod`, and every `Add*` overload**

Add `public string Expression { get; set; }` to all six tag-scoped attribute classes.

Extend `HookEntry` with a `Func<IReadOnlyList<string>, bool>` field, compiled once at construction when an `expression` string is given:

```csharp
private readonly struct HookEntry
{
    public HookEntry(MethodInfo method, IReadOnlyList<string> tags, int order = 0, string expression = null)
    {
        Method = method;
        Tags = tags;
        Order = order;
        CompiledExpression = expression == null ? null : TagExpression.Parse(expression);
    }

    public MethodInfo Method { get; }
    public IReadOnlyList<string> Tags { get; }
    public int Order { get; }
    public Func<IReadOnlyList<string>, bool> CompiledExpression { get; }
}
```

In `ScanMethod`, before adding each of the six hook kinds, check for a `Tags`+`Expression` conflict and skip (log, don't throw) - e.g. for `BeforeScenarioAttribute`:

```csharp
var before = method.GetCustomAttribute<BeforeScenarioAttribute>(inherit: false);
if (before != null)
{
    if (before.Tags.Count > 0 && before.Expression != null)
    {
        UnityEngine.Debug.LogError($"Pickle: [BeforeScenario] on {method.DeclaringType?.FullName}.{method.Name} has both Tags and an Expression - not registered.");
    }
    else
    {
        try
        {
            _beforeHooks.Add(new HookEntry(method, before.Tags, before.Order, before.Expression));
        }
        catch (PickleTagExpressionException e)
        {
            UnityEngine.Debug.LogError($"Pickle: invalid [BeforeScenario] Expression on {method.DeclaringType?.FullName}.{method.Name} - {e.Message}");
        }
    }
}
```

(same shape at all six call sites - the `catch` around the `HookEntry` construction is what makes a malformed `Expression` string "recorded, not thrown", matching the Tags+Expression conflict's own handling.)

Add a trailing `string expression = null` parameter to all six `Add*` methods, passed straight into `HookEntry`'s new constructor parameter.

In `Matches`, check `CompiledExpression` first:

```csharp
private static bool Matches(HookEntry entry, IReadOnlyList<string> scenarioTags) =>
    entry.CompiledExpression != null
        ? entry.CompiledExpression(scenarioTags)
        : entry.Tags.Count == 0 || entry.Tags.Any(t => scenarioTags.Contains(t));
```

(`Matches` currently takes `(IReadOnlyList<string> hookTags, IReadOnlyList<string> scenarioTags)` - change its signature to take the whole `HookEntry` instead, updating its one call site in `RunHooks` accordingly.)

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `HookRegistryTests` fixture with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: add Expression to every tag-scoped hook attribute, built on TagExpression"
```

---

### Task 5: Tag-expression scenario filtering (`PickleTagFilter`)

**Files:**
- Create: `Editor/Execution/PickleTagFilter.cs`
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (`BuildFeatureSuite`'s scenario loop only)
- Test: `Tests/Editor/Execution/PickleTagFilterTests.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: `TagExpression.Parse(string)` (Task 3).
- Produces: `public static class PickleTagFilter` with `public static string Expression { get; set; }` and `internal static bool Matches(IReadOnlyList<string> tags)` - consumed by `GherkinSuiteAttribute.BuildFeatureSuite`.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Execution/PickleTagFilterTests.cs` (new file):

```csharp
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class PickleTagFilterTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void Matches_NoExpressionSet_AlwaysMatches()
        {
            Assert.IsTrue(PickleTagFilter.Matches(new[] { "anything" }));
            Assert.IsTrue(PickleTagFilter.Matches(Array.Empty<string>()));
        }

        [Test]
        public void Matches_UsesTheSetExpression()
        {
            PickleTagFilter.Expression = "@smoke and not @slow";
            Assert.IsTrue(PickleTagFilter.Matches(new[] { "smoke" }));
            Assert.IsFalse(PickleTagFilter.Matches(new[] { "smoke", "slow" }));
        }
    }
}
```

Add `using System;` for `Array.Empty`.

Add to `GherkinSuiteAttributeTests.cs`:

```csharp
[TearDown]
public void TearDown() => PickleTagFilter.Expression = null;

[Test]
public void BuildFrom_PickleTagFilterExcludesANonMatchingScenario_FromTheGeneratedSuite()
{
    PickleTagFilter.Expression = "@smoke";
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: F\n  @smoke\n  Scenario: Keep\n    Given step one\n  Scenario: Drop\n    Given step one\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var names = suites.Single(s => s.Name == "F").Tests.Select(t => t.Name).ToList();
        Assert.AreEqual(new[] { "Keep" }, names);
    }
    finally { DeleteTempFeature(featurePath); }
}

[Test]
public void BuildFrom_PickleTagFilter_LeavesScenarioTestNames_MatchingOnlyTheBuiltScenarios()
{
    PickleTagFilter.Expression = "@smoke";
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: F\n  @smoke\n  Scenario: Keep\n    Given step one\n  Scenario: Drop\n    Given step one\n");
    try
    {
        new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var run = PickleFeatureRun.FeatureSuitesByFullName.Values.Single(r => r.FeatureName == "F");
        Assert.AreEqual(1, run.ScenarioTestNames.Count);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

(`TearDown` is new to this file - add it as a new member of the `GherkinSuiteAttributeTests` class, not replacing anything.)

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "PickleTagFilterTests|BuildFrom_PickleTagFilterExcludesANonMatchingScenario_FromTheGeneratedSuite|BuildFrom_PickleTagFilter_LeavesScenarioTestNames_MatchingOnlyTheBuiltScenarios"`
Expected: FAIL to compile (`PickleTagFilter` doesn't exist yet).

- [ ] **Step 3: Implement `Editor/Execution/PickleTagFilter.cs`**

```csharp
using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Execution
{
    public static class PickleTagFilter
    {
        private const string EnvironmentVariable = "PICKLE_TAG_FILTER";

        private static string _expression;
        private static bool _expressionRead;
        private static string _compiledFor;
        private static Func<IReadOnlyList<string>, bool> _compiled;

        public static string Expression
        {
            get
            {
                if (!_expressionRead)
                {
                    _expression = Environment.GetEnvironmentVariable(EnvironmentVariable);
                    _expressionRead = true;
                }
                return _expression;
            }
            set
            {
                _expression = value;
                _expressionRead = true;
            }
        }

        internal static bool Matches(IReadOnlyList<string> tags)
        {
            var expression = Expression;
            if (string.IsNullOrEmpty(expression))
                return true;

            if (_compiled == null || _compiledFor != expression)
            {
                _compiled = TagExpression.Parse(expression);
                _compiledFor = expression;
            }

            return _compiled(tags);
        }
    }
}
```

- [ ] **Step 4: Wire the filter into `GherkinSuiteAttribute.BuildFeatureSuite`**

In `Editor/Execution/GherkinSuiteAttribute.cs`, inside `BuildFeatureSuite`'s `foreach (var scenario in feature.Scenarios)` / `foreach (var scenarioCase in cases)` loop, add a guard as the first line of the inner loop body:

```csharp
foreach (var scenarioCase in cases)
{
    if (!PickleTagFilter.Matches(scenarioCase.Tags))
        continue;

    var testName = UniqueName(scenarioCase.TestName, usedTestNames);
    // ... unchanged from here
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `GherkinSuiteAttributeTests` fixture with no filter (confirms every existing, filter-unset test's behavior is unchanged, since `PickleTagFilter.Matches` returns `true` with no expression set).
Expected: PASS on all.

- [ ] **Step 6: Commit**

```bash
git add Editor/Execution/PickleTagFilter.cs Editor/Execution/GherkinSuiteAttribute.cs \
        Tests/Editor/Execution/PickleTagFilterTests.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "feat: add PickleTagFilter, excluding non-matching scenarios from the generated suite"
```

---

### Task 6: `RunContainer` - a first-class run-scoped DI tier

**Files:**
- Create: `Editor/Discovery/RunContainer.cs`
- Modify: `Editor/Discovery/FeatureContainer.cs` (optional `RunContainer parent` constructor parameter)
- Test: `Tests/Editor/Discovery/RunContainerTests.cs`
- Test: `Tests/Editor/Discovery/FeatureContainerTests.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `public class RunContainer { public void Register<T>(T instance); internal bool TryResolve(Type type, out object instance); }`. `FeatureContainer`'s constructor gains an optional `RunContainer parent = null` parameter - Task 7 is the only caller that passes one.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Discovery/RunContainerTests.cs` (new file, mirroring `FeatureContainerTests.cs`'s existing style):

```csharp
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class RunContainerTests
    {
        [Test]
        public void TryResolve_NothingRegistered_ReturnsFalse()
        {
            var container = new RunContainer();
            Assert.IsFalse(container.TryResolve(typeof(string), out _));
        }

        [Test]
        public void TryResolve_ARegisteredInstance_ReturnsItUnchanged()
        {
            var container = new RunContainer();
            container.Register("hello");
            Assert.IsTrue(container.TryResolve(typeof(string), out var instance));
            Assert.AreEqual("hello", instance);
        }
    }
}
```

Add to `FeatureContainerTests.cs`:

```csharp
[Test]
public void TryResolve_NothingRegisteredLocally_FallsBackToTheRunContainerParent()
{
    var run = new RunContainer();
    run.Register(42);
    var feature = new FeatureContainer(run);
    Assert.IsTrue(feature.TryResolve(typeof(int), out var instance));
    Assert.AreEqual(42, instance);
}

[Test]
public void TryResolve_ARegisteredInstance_TakesPrecedenceOverTheRunContainerParent()
{
    var run = new RunContainer();
    run.Register(1);
    var feature = new FeatureContainer(run);
    feature.Register(2);
    Assert.IsTrue(feature.TryResolve(typeof(int), out var instance));
    Assert.AreEqual(2, instance);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "RunContainerTests|TryResolve_NothingRegisteredLocally_FallsBackToTheRunContainerParent|TryResolve_ARegisteredInstance_TakesPrecedenceOverTheRunContainerParent"`
Expected: FAIL to compile (`RunContainer` doesn't exist yet; `FeatureContainer`'s constructor takes no parameter).

- [ ] **Step 3: Implement `RunContainer` and widen `FeatureContainer`**

`Editor/Discovery/RunContainer.cs` - same shape as `FeatureContainer.cs`:

```csharp
using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>A constructor-injection container scoped to one Test Runner invocation, living as long as
    /// ScenarioRunner.CurrentRunContainer does. Like FeatureContainer, it never auto-constructs a type just
    /// because something asked for it - only what a [BeforeTestRun] hook explicitly Register{T}s is run-scoped.</summary>
    public class RunContainer
    {
        private readonly Dictionary<Type, object> _instances = new();

        public void Register<T>(T instance) => _instances[typeof(T)] = instance;

        internal bool TryResolve(Type type, out object instance) => _instances.TryGetValue(type, out instance);
    }
}
```

In `Editor/Discovery/FeatureContainer.cs`, add a constructor and widen `TryResolve`:

```csharp
private readonly RunContainer _parent;

public FeatureContainer(RunContainer parent = null) => _parent = parent;

internal bool TryResolve(Type type, out object instance) =>
    _instances.TryGetValue(type, out instance) || (_parent != null && _parent.TryResolve(type, out instance));
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `FeatureContainerTests` fixture with no filter (confirms the parameterless `new FeatureContainer()` call sites elsewhere are unaffected, since `parent` defaults to `null`).
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/RunContainer.cs Editor/Discovery/FeatureContainer.cs \
        Tests/Editor/Discovery/RunContainerTests.cs Tests/Editor/Discovery/FeatureContainerTests.cs
git commit -m "feat: add RunContainer, a run-scoped DI tier that FeatureContainer now falls back to"
```

---

### Task 7: `[BeforeTestRun]`/`[AfterTestRun]` hooks

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs` (two new attributes, two new `HookEntry` lists, two new `Run*` methods)
- Modify: `Editor/Execution/ScenarioRunner.cs` (`CurrentRunContainer`/paired `ScenarioContainer` statics, `RunBeforeTestRun()`/`RunAfterTestRun()`)
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun.FeatureContainer`'s one line)
- Modify: `Editor/Reporting/PrettyReportCallbacks.cs` (`RunStarted`/`RunFinished`)
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`
- Test: `Tests/Editor/Reporting/PrettyReportCallbacksTests.cs`

**Interfaces:**
- Consumes: `RunContainer` (Task 6), `PickleFeatureRun.FeatureSuitesByFullName` (existing), `PickleFeatureRun.Hooks` (existing).
- Produces: `BeforeTestRunAttribute`/`AfterTestRunAttribute` (both with `Order`, no `Tags`/`Expression` - a run has no tags). `ScenarioRunner.CurrentRunContainer` (internal static `RunContainer`, lazily created), `ScenarioRunner.RunBeforeTestRun()`/`RunAfterTestRun()` (public static, no parameters).

- [ ] **Step 1: Write the failing tests**

Add to `HookRegistryTests.cs` (new, unique fixture):

```csharp
[PickleIgnore]
class RunLevelHooks
{
    public static List<string> Calls = new();
    [BeforeTestRun(Order = 2)] public void Second() => Calls.Add("second");
    [BeforeTestRun(Order = 1)] public void First() => Calls.Add("first");
    [AfterTestRun] public void After() => Calls.Add("after");
}
```

```csharp
[Test]
public void RunBeforeTestRun_RunsHooksInOrderAscending()
{
    RunLevelHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(RunLevelHooks));
    var e = registry.RunBeforeTestRun(new ScenarioContainer());
    while (e.MoveNext()) { }
    Assert.AreEqual(new[] { "first", "second" }, RunLevelHooks.Calls);
}

[Test]
public void RunAfterTestRun_RunsTheAfterTestRunHook()
{
    RunLevelHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(RunLevelHooks));
    var e = registry.RunAfterTestRun(new ScenarioContainer());
    while (e.MoveNext()) { }
    Assert.AreEqual(new[] { "after" }, RunLevelHooks.Calls);
}
```

Add to `PrettyReportCallbacksTests.cs` (new fixture, mirroring `ExplicitFeatureHooks`' existing explicit-registration style - these must NOT carry `[BeforeTestRun]`/`[AfterTestRun]` attributes, or every other test's real `RunStarted`/`RunFinished` call in this fixture would also fire them):

```csharp
class ExplicitRunHooks
{
    public static List<string> Calls = new();
    public StateHoldingSingleton Seen;
    public void RecordingBefore(RunContainer run)
    {
        Calls.Add("before");
        run.Register(new StateHoldingSingleton { Value = 7 });
    }
    public void RecordingAfter() => Calls.Add("after");
    public IEnumerator NeverFinishingBefore() { Calls.Add("never-start"); while (true) yield return null; }
}

class StateHoldingSingleton { public int Value; }
```

```csharp
[Test]
public void RunStarted_RunsEveryKnownRegistrysBeforeTestRunHooks_Once()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
    feature.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
    ExplicitRunHooks.Calls.Clear();

    new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

    Assert.AreEqual(new[] { "before" }, ExplicitRunHooks.Calls);
}

[Test]
public void RunFinished_RunsEveryKnownRegistrysAfterTestRunHooks()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
    feature.Hooks.AddAfterTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingAfter)));
    ExplicitRunHooks.Calls.Clear();

    new PrettyReportCallbacks.Callbacks().RunFinished(null);

    Assert.AreEqual(new[] { "after" }, ExplicitRunHooks.Calls);
}

[Test]
public void RunContainer_StateRegisteredInBeforeTestRun_IsVisibleToAFeaturesContainer()
{
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
    feature.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));

    new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

    Assert.IsTrue(feature.FeatureContainer.TryResolve(typeof(StateHoldingSingleton), out var registered));
    Assert.AreEqual(7, ((StateHoldingSingleton)registered).Value);
}

[Test]
public void RunStarted_TwoFeaturesSharingOneHookRegistry_RunsBeforeTestRunOnlyOnce()
{
    // A and B are both backed by GetType().Assembly, so PickleFeatureRun.For caches one shared
    // HookRegistry for both - the KnownHookRegistries().Distinct() dedup must fire it once, not twice.
    var featureA = new PickleFeatureRun("A", GetType().Assembly);
    var featureB = new PickleFeatureRun("B", GetType().Assembly);
    PickleFeatureRun.FeatureSuitesByFullName["Suite.A"] = featureA;
    PickleFeatureRun.FeatureSuitesByFullName["Suite.B"] = featureB;
    featureA.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
    ExplicitRunHooks.Calls.Clear();

    new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

    Assert.AreEqual(new[] { "before" }, ExplicitRunHooks.Calls,
        "A and B share one HookRegistry for this assembly - must fire once, not twice");
}

[Test]
public void RunStarted_TwoDifferentAssembliesHookRegistries_EachFireTheirOwnBeforeTestRunOnce()
{
    // Review Focus: "once per run" means once per participating assembly's own HookRegistry, not a
    // single global firing shared across every assembly in the run - this is the case that would catch
    // a wrong implementation that dedups by something other than registry identity (e.g. a single
    // process-wide "already ran" bool).
    var featureInThisAssembly = new PickleFeatureRun("A", GetType().Assembly);
    var featureInPickleAssembly = new PickleFeatureRun("B", typeof(HookRegistry).Assembly);
    PickleFeatureRun.FeatureSuitesByFullName["Suite.A"] = featureInThisAssembly;
    PickleFeatureRun.FeatureSuitesByFullName["Suite.B"] = featureInPickleAssembly;
    featureInThisAssembly.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
    featureInPickleAssembly.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
    ExplicitRunHooks.Calls.Clear();

    new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

    Assert.AreEqual(new[] { "before", "before" }, ExplicitRunHooks.Calls,
        "two genuinely different assemblies' HookRegistries each fire their own [BeforeTestRun] once - not a single global firing");
}

[Test]
public void RunStarted_ABeforeTestRunHookThatNeverFinishes_IsCutShort_AndRecordsIt()
{
    // Review Focus: RunStarted/RunFinished are synchronous void callbacks with no live coroutine pump -
    // a [BeforeTestRun] hook that returns IEnumerator and waits on real frames is always bounded, never
    // given them, mirroring the existing AfterFeature backstop's own cut-short handling.
    var feature = new PickleFeatureRun("F", GetType().Assembly);
    PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
    feature.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.NeverFinishingBefore)));

    new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

    var recorded = ReportAccumulator.Drain().Single(r => r.ScenarioTestName == "[BeforeTestRun]");
    Assert.IsFalse(recorded.Passed);
}
```

Add `[TearDown]` cleanup for the new statics to this fixture's existing `[SetUp]`/`[TearDown]` (see Step 3 - `ScenarioRunner` needs a test-visible reset, same reasoning as its existing `_pendingCleanup`/`PendingAfterFeature` statics already being flushed in this fixture's `[SetUp]`). Add `using System.Collections;` to this test file if not already present (for `IEnumerator` in `NeverFinishingBefore`).

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "RunBeforeTestRun_RunsHooksInOrderAscending|RunAfterTestRun_RunsTheAfterTestRunHook|RunStarted_RunsEveryKnownRegistrysBeforeTestRunHooks_Once|RunFinished_RunsEveryKnownRegistrysAfterTestRunHooks|RunContainer_StateRegisteredInBeforeTestRun_IsVisibleToAFeaturesContainer|RunStarted_TwoFeaturesSharingOneHookRegistry_RunsBeforeTestRunOnlyOnce|RunStarted_TwoDifferentAssembliesHookRegistries_EachFireTheirOwnBeforeTestRunOnce|RunStarted_ABeforeTestRunHookThatNeverFinishes_IsCutShort_AndRecordsIt"`
Expected: FAIL to compile (`BeforeTestRunAttribute`/`AddBeforeTestRun`/etc. don't exist yet).

- [ ] **Step 3: Implement the two new attributes, `HookEntry` lists, and `Run*`/`Add*` methods in `HookRegistry.cs`**

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeTestRunAttribute : Attribute { public int Order { get; set; } }

[AttributeUsage(AttributeTargets.Method)]
public class AfterTestRunAttribute : Attribute { public int Order { get; set; } }
```

Add `_beforeTestRun`/`_afterTestRun` lists (`List<HookEntry>`, same as every other tier). In `ScanMethod`, read both attributes the same way as the other six (no `Tags`/`Expression` conflict check needed - these two attributes have neither property):

```csharp
var beforeTestRun = method.GetCustomAttribute<BeforeTestRunAttribute>(inherit: false);
if (beforeTestRun != null)
    _beforeTestRun.Add(new HookEntry(method, Array.Empty<string>(), beforeTestRun.Order));

var afterTestRun = method.GetCustomAttribute<AfterTestRunAttribute>(inherit: false);
if (afterTestRun != null)
    _afterTestRun.Add(new HookEntry(method, Array.Empty<string>(), afterTestRun.Order));
```

Add `AddBeforeTestRun(MethodInfo method, int order = 0)`/`AddAfterTestRun(MethodInfo method, int order = 0)`, mirroring the other six `Add*` methods (`_beforeTestRun.Add(new HookEntry(method, Array.Empty<string>(), order));`).

Add `RunBeforeTestRun(ScenarioContainer container)`/`RunAfterTestRun(ScenarioContainer container)`, built on the existing `RunAndRethrow` (an empty `scenarioTags` array always satisfies the no-tags/no-expression `Matches` check, so every registered run-level hook always "matches"):

```csharp
public IEnumerator RunBeforeTestRun(ScenarioContainer container) =>
    RunAndRethrow(_beforeTestRun, container, stopAtFirstFailure: true, Array.Empty<string>());

public IEnumerator RunAfterTestRun(ScenarioContainer container) =>
    RunAndRethrow(_afterTestRun, container, stopAtFirstFailure: false, Array.Empty<string>());
```

- [ ] **Step 4: Add `ScenarioRunner.CurrentRunContainer` and `RunBeforeTestRun()`/`RunAfterTestRun()`**

In `Editor/Execution/ScenarioRunner.cs`, add two new static fields alongside the existing `_pendingCleanup`/`PendingAfterFeature`:

```csharp
private static RunContainer _currentRunContainer;
private static ScenarioContainer _runScenarioContainer;

internal static RunContainer CurrentRunContainer => _currentRunContainer ??= new RunContainer();

private static ScenarioContainer RunScenarioContainer()
{
    if (_runScenarioContainer == null)
    {
        _runScenarioContainer = new ScenarioContainer();
        _runScenarioContainer.Register(CurrentRunContainer);
    }
    return _runScenarioContainer;
}
```

Add the two new public entry points, mirroring `RunPendingAfterFeatures`' existing shape (dedup by registry identity, log+record any failure the same way `RunAfterFeatureAndRecord` already does for its own un-attributable failures):

```csharp
public static void RunBeforeTestRun()
{
    // Fresh pair for this run - a genuine Test Runner invocation always starts clean. A direct
    // ScenarioRunner.Run caller bypassing the Test Runner (this file's own tests) never calls this at
    // all, so CurrentRunContainer's own lazy-create fallback is what it gets instead.
    _currentRunContainer = new RunContainer();
    _runScenarioContainer = null;

    foreach (var hooks in KnownHookRegistries())
        RunBounded(RunLevelHookAndRecord(hooks.RunBeforeTestRun(RunScenarioContainer()), "[BeforeTestRun]"));
}

public static void RunAfterTestRun()
{
    foreach (var hooks in KnownHookRegistries())
        RunBounded(RunLevelHookAndRecord(hooks.RunAfterTestRun(RunScenarioContainer()), "[AfterTestRun]"));
}

private static IEnumerable<HookRegistry> KnownHookRegistries() =>
    PickleFeatureRun.FeatureSuitesByFullName.Values.Select(r => r.Hooks).Distinct();

// Mirrors RunAfterFeatureAndRecord's own finished-flag pattern exactly: a thrown failure OR a cut-short
// pump (RunBounded's bound reached, finished never set true) both get logged and recorded - a run-level
// hook that merely stalls is not silently swallowed just because nothing threw.
private static IEnumerator RunLevelHookAndRecord(IEnumerator routine, string label)
{
    var finished = false;
    Exception failure = null;
    var pump = CoroutineRunner.Run(routine, e => failure = e);
    try
    {
        while (pump.MoveNext())
            yield return pump.Current;
        finished = true;
    }
    finally
    {
        (pump as IDisposable)?.Dispose();

        if (failure != null)
        {
            UnityEngine.Debug.LogError($"Pickle: {label} failed: {failure.Message}");
            UnityEngine.Debug.LogException(failure);
            Record(label, failure.Message);
        }
        else if (!finished)
        {
            var message = $"{label} was cut short before it finished. (Outside a running test it cannot " +
                $"wait for frames, so it gets at most {CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS} steps.)";
            UnityEngine.Debug.LogError($"Pickle: {message}");
            Record(label, message);
        }
    }
}

private static void Record(string label, string message) =>
    ReportAccumulator.Record(new PickleScenarioResult
    {
        FeatureName = label,
        ScenarioTestName = label,
        Steps = new List<PickleStepResult> { new PickleStepResult(label, false, message) }
    });
```

(`KnownHookRegistries` needs `using System.Linq;`, already present in this file. `RunBounded` already swallows any exception that escapes its argument - see its existing implementation - so wrapping this call in its own `try`/`catch` is unnecessary.)

- [ ] **Step 5: Thread `RunContainer` into `PickleFeatureRun.FeatureContainer`**

In `Editor/Execution/GherkinSuiteAttribute.cs`, change:

```csharp
public FeatureContainer FeatureContainer => _featureContainer ??= new FeatureContainer();
```

to:

```csharp
public FeatureContainer FeatureContainer => _featureContainer ??= new FeatureContainer(ScenarioRunner.CurrentRunContainer);
```

- [ ] **Step 6: Call `RunBeforeTestRun()`/`RunAfterTestRun()` from `PrettyReportCallbacks`**

In `Editor/Reporting/PrettyReportCallbacks.cs`:

```csharp
public void RunStarted(ITestAdaptor testsToRun)
{
    ComputeScheduledFeatureCounts(testsToRun);
    ScenarioRunner.RunBeforeTestRun();
}

public void RunFinished(ITestResultAdaptor result)
{
    ScenarioRunner.RunPendingCleanup();
    ScenarioRunner.RunPendingAfterFeatures();
    ScenarioRunner.RunAfterTestRun();
    PrettyReportWriter.WriteToFile(ReportAccumulator.Drain(), ReportPath);
}
```

- [ ] **Step 7: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `HookRegistryTests`/`ScenarioRunnerTests`/`PrettyReportCallbacksTests`/`GherkinSuiteAttributeTests` fixtures with no filter (confirms `RunStarted`/`RunFinished`'s existing behavior for every other test is unaffected by the two new calls, since none of those tests' fixtures carry `[BeforeTestRun]`/`[AfterTestRun]`).
Expected: PASS on all.

- [ ] **Step 8: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Editor/Execution/ScenarioRunner.cs Editor/Execution/GherkinSuiteAttribute.cs \
        Editor/Reporting/PrettyReportCallbacks.cs Tests/Editor/Execution/HookRegistryTests.cs Tests/Editor/Reporting/PrettyReportCallbacksTests.cs
git commit -m "feat: add [BeforeTestRun]/[AfterTestRun] hooks, backed by RunContainer"
```

---

### Task 8: ADRs, architecture docs, and closing the four board cards

**Files:**
- Create: `docs/adr/0024-hook-ordering.md`
- Create: `docs/adr/0025-scenario-context.md`
- Create: `docs/adr/0026-tag-expressions-for-hooks-and-filtering.md`
- Create: `docs/adr/0027-run-wide-hooks-and-run-container.md`
- Modify: `docs/adr/README.md` (four new index rows)
- Modify: `docs/ARCHITECTURE.md` (Execution section)
- Modify: the four cards under `Pickle/boards/backlog/todo/` (now implemented) via `dnj move`

No new tests - this records decisions Tasks 1-7 already implemented and verified, and closes the board cards. (`expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` stays in `todo/` - out of scope, see the spec's Non-goals.)

- [ ] **Step 1: Write the four ADRs**

Follow the existing four-part format (`docs/adr/0016-step-level-hooks.md`, `docs/adr/0017-feature-scoped-hooks.md`). Each ADR's **Context** is that card's own "Behaviour" section; **Decision** is this plan's own Decisions (Task 1 for 0024; Task 2 for 0025; Tasks 3-5 for 0026; Tasks 6-7 for 0027); **Consequences** names what each enables and its known limitation (0024: ordering is per-tier, never cross-tier; 0025: same read-safety caveat as `IStepContext`; 0026: filtering is CI/CLI-only, the Editor-UI card is tracked separately; 0027: `[BeforeTestRun]`/`[AfterTestRun]` never get real frames, and "once per run" really means "once per run, per participating `HookRegistry`" - see the spec's own correction); **References** point to this plan, the spec (`docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md`), and each ADR's own board card(s) (`add-hook-ordering-control.md` for 0024, `expose-scenario-context-to-hooks.md` for 0025, `support-tag-expressions-for-hooks-and-filters.md` + `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui.md` for 0026, `add-beforetestrun-and-aftertestrun-hooks.md` for 0027).

- [ ] **Step 2: Add the four rows to `docs/adr/README.md`'s index table**

```
| [0024](0024-hook-ordering.md) | Order every hook attribute, ascending within its own tier | Accepted |
| [0025](0025-scenario-context.md) | Expose IScenarioContext to every hook tier | Accepted |
| [0026](0026-tag-expressions-for-hooks-and-filtering.md) | and/or/not/parens tag expressions for hooks and CI scenario filtering | Accepted |
| [0027](0027-run-wide-hooks-and-run-container.md) | BeforeTestRun/AfterTestRun hooks and a run-scoped DI tier | Accepted |
```

- [ ] **Step 3: Update `docs/ARCHITECTURE.md`**

In the Execution section, after the existing feature-hooks bullet: add one bullet for hook ordering (see ADR 0024); one for `IScenarioContext` (see ADR 0025); one for `TagExpression`/`PickleTagFilter` (see ADR 0026); one for `[BeforeTestRun]`/`[AfterTestRun]` and `RunContainer` (see ADR 0027).

- [ ] **Step 4: Move the four cards to Done**

```bash
dnj move add-hook-ordering-control done
dnj move expose-scenario-context-to-hooks done
dnj move support-tag-expressions-for-hooks-and-filters done
dnj move add-beforetestrun-and-aftertestrun-hooks done
```

- [ ] **Step 5: Commit**

```bash
git add docs/adr/0024-hook-ordering.md docs/adr/0025-scenario-context.md \
        docs/adr/0026-tag-expressions-for-hooks-and-filtering.md docs/adr/0027-run-wide-hooks-and-run-container.md \
        docs/adr/README.md docs/ARCHITECTURE.md Pickle/boards/backlog
git commit -m "docs: record ADRs 0024-0027 and move the four group-4 cards to Done"
```
