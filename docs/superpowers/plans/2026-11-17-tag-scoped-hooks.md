# Tag-Scoped BeforeScenario/AfterScenario Hooks Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let `[BeforeScenario("ui")]`/`[AfterScenario("ui")]` run only for scenarios carrying the `@ui` tag (feature + scenario + Examples-row union), with OR semantics across multiple tags and full backward compatibility for today's untagged hooks.

**Architecture:** `PickleScenarioCase.Tags` grows from "this case's own Examples-row tags" into the full feature+scenario+case tag union (computed once in `ScenarioStepListBuilder.Build`, which already has the pieces), so it flows end to end through the same object that already reaches `ScenarioRunner.Run` - no new parameter threaded separately. `GherkinSuiteAttribute` is simplified to read that same union for its NUnit `Category` properties instead of recomputing it. `BeforeScenarioAttribute`/`AfterScenarioAttribute` gain a `params string[] tags` constructor; `HookRegistry` pairs each scanned/registered hook with its declared tags and skips a hook whose tags don't intersect the running scenario's tags.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Execution`/`Editor.Discovery` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-17-tag-scoped-hooks-design.md`

## Global Constraints

- Untagged `[BeforeScenario]`/`[AfterScenario]` (no arguments, today's shape) keep running for every scenario, unconditionally - tag-scoping is opt-in.
- A hook with tags runs iff at least one of its tags is present in the scenario's tag set - OR semantics, no AND/NOT tag expressions (non-goal).
- A tag given to the attribute with or without a leading `@` (`"ui"` or `"@ui"`) is accepted; matching is exact, case-sensitive, always on the stripped form.
- `PickleScenarioCase.Tags` becomes the full feature+scenario+case union (stripped of `@`, deduped) for **every** case, outline or not - not just Examples-row tags.
- `StripTagPrefix` lives in exactly one place, `ScenarioStepListBuilder.StripTagPrefix` (`internal static`); `GherkinSuiteAttribute` reuses it rather than keeping its own copy (ADR 0011: prefer sharing this kind of helper between sibling types in the same namespace over duplicating it).
- The `internal` `HookRegistry.RunBeforeScenario`/`RunAfterScenario(container, scenarioTags, failures)` overloads (the ones `ScenarioRunner.Run` calls) take `scenarioTags` as a required parameter, not optional - a future call site cannot forget it and silently disable the feature. Only the *public*, no-`failures` overloads (today's test call sites, `RunBeforeScenario(container)`) default it to empty.
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001 - a single-runtime run is not a complete verification.
- New ADR: `docs/adr/0014-tag-scoped-hooks.md`, referencing the spec (Task 4).

## Review Focus

- **A tag given with a leading `@` on the attribute** (`[BeforeScenario("@ui")]`) must match a scenario tagged `@ui` exactly as `[BeforeScenario("ui")]` would - a half-stripped comparison (one side keeps `@`, the other doesn't) silently never matches. Owned by Task 3.
- **A plain (non-outline) `Scenario`'s `PickleScenarioCase.Tags`** must carry the feature+scenario union - today's non-outline branch builds a case with no tags at all, making this the shape most likely to get missed and leave both hook-matching and NUnit `Category` silently empty. Owned by Task 1.
- **A scenario with zero tags, against a hook that declares tags**, must simply skip that hook - not throw, not run it, not treat "no scenario tags" as "match everything." Owned by Task 3.
- **Two before-hooks where only one's tags match the running scenario** - the non-matching one must be skipped with no side effects, while hook-failure short-circuiting and invocation order among the hooks that *do* run stay exactly as they are today. Owned by Task 3.
- **An Examples-row tag that only one block carries** (the existing two-blocks-one-tagged shape already covered by `GherkinSuiteAttributeTests.BuildFrom_BuildsEveryExamplesBlock_AndAppliesABlocksTagsOnlyToItsOwnRows`) must flow into tag-scoped hook matching for that row's case too, not just into `Category`. Owned by Task 1.

---

### Task 1: Fold the full tag union into `PickleScenarioCase.Tags`

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Produces: `ScenarioStepListBuilder.Build(PickleFeature feature, PickleScenario scenario) -> IReadOnlyList<PickleScenarioCase>`, where every returned case's `.Tags` is `feature.Tags ∪ scenario.Tags ∪ (that row's Examples tags, for an outline)`, each entry stripped of a leading `@` and deduplicated. `internal static string StripTagPrefix(string tag)` (moved here from `GherkinSuiteAttribute`, unchanged behavior: strips one leading `@` if present).
- Consumes: nothing new.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Build_NonOutlineCase_TagsAreTheFeatureAndScenarioUnion_Stripped()
{
    var feature = new PickleFeature("F", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>(), new[] { "@slow" });
    var scenario = new PickleScenario("S", new[] { Step("x") }, new[] { "@smoke" }, null);

    var cases = ScenarioStepListBuilder.Build(feature, scenario);

    CollectionAssert.AreEquivalent(new[] { "slow", "smoke" }, cases[0].Tags);
}

[Test]
public void Build_OutlineRow_TagsAreFeatureScenarioAndRowUnion_Stripped()
{
    var feature = new PickleFeature("F", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>(), new[] { "@slow" });
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["v"] = "1" } };
    var examples = new PickleExamples(new[] { "v" }, rows, new[] { (IReadOnlyList<string>)new[] { "@second" } });
    var scenario = new PickleScenario("O", new[] { Step("x") }, new[] { "@smoke" }, examples);

    var cases = ScenarioStepListBuilder.Build(feature, scenario);

    CollectionAssert.AreEquivalent(new[] { "slow", "smoke", "second" }, cases[0].Tags);
}

[Test]
public void StripTagPrefix_RemovesOneLeadingAt_ButLeavesAnUnprefixedTagUnchanged()
{
    Assert.AreEqual("ui", ScenarioStepListBuilder.StripTagPrefix("@ui"));
    Assert.AreEqual("ui", ScenarioStepListBuilder.StripTagPrefix("ui"));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Build_NonOutlineCase_TagsAreTheFeatureAndScenarioUnion_Stripped|Build_OutlineRow_TagsAreFeatureScenarioAndRowUnion_Stripped|StripTagPrefix_RemovesOneLeadingAt_ButLeavesAnUnprefixedTagUnchanged"`
Expected: FAIL (`StripTagPrefix` does not exist; `cases[0].Tags` is empty for the non-outline case and row-only for the outline case).

- [ ] **Step 3: Implement in `ScenarioStepListBuilder.cs`**

Add `internal static string StripTagPrefix(string tag) => tag.StartsWith("@") ? tag.Substring(1) : tag;`.

In `Build`, compute `var tags = feature.Tags.Concat(scenario.Tags).Select(StripTagPrefix).Distinct().ToList();` once, before the `scenario.Examples == null` check. Pass `tags` as the non-outline case's `PickleScenarioCase` constructor argument (today it passes none). For an outline row, pass `tags.Concat(scenario.Examples.TagsForRow(i).Select(StripTagPrefix)).Distinct().ToList()` instead of the bare `scenario.Examples.TagsForRow(i)` used today.

Update `PickleScenarioCase.Tags`'s XML doc (currently "Tags that apply to this case only...") to describe the new, wider meaning: every tag this case carries - feature, scenario, and (for an outline row) that row's own Examples-block tags, stripped and deduplicated.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2.
Expected: PASS. Also run the full `ScenarioStepListBuilderTests` fixture (no filter) to confirm no regression.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "feat: PickleScenarioCase.Tags carries the full feature+scenario+case tag union"
```

---

### Task 2: Consolidate `GherkinSuiteAttribute`'s Category tagging onto the same union

**Files:**
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: `ScenarioStepListBuilder.StripTagPrefix` (Task 1) and `PickleScenarioCase.Tags` as the full union (Task 1).
- Produces: no new public surface - `BuildFeatureSuite`'s NUnit `Category` assignment for a successfully-built case now reads `scenarioCase.Tags` directly; the local feature+scenario tag union is kept only for the outline-expansion-failure fallback test (no `PickleScenarioCase` exists for it).

- [ ] **Step 1: Write the failing test**

```csharp
[Test]
public void BuildFrom_OutlineExpansionFailure_StillTagsTheFallbackTestWithFeatureAndScenarioTags()
{
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "@slow\nFeature: F\n  @smoke\n  Scenario Outline: Bad\n    Given step <missing>\n    Examples:\n      | v |\n      | 1 |\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var test = suites.Single(s => s.Name == "F").Tests.Single();
        CollectionAssert.AreEquivalent(new[] { "slow", "smoke" }, test.Properties["Category"]);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

This pins the one path that keeps its own local tag union after this task's refactor (the outline-expansion-failure fallback, which has no `PickleScenarioCase` to read from).

- [ ] **Step 2: Run it, and the existing Category tests, to confirm the baseline is green**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "BuildFrom_OutlineExpansionFailure_StillTagsTheFallbackTestWithFeatureAndScenarioTags|BuildFrom_AddsEachTagAsAnNUnitCategory|BuildFrom_AddsFeatureTagsToEveryScenarioAsCategories|BuildFrom_BuildsEveryExamplesBlock_AndAppliesABlocksTagsOnlyToItsOwnRows|BuildFrom_BuildsScenariosNestedInARule"`
Expected: PASS - this task is a pure refactor (no new tagging behavior for the successfully-built-case path), so these are the regression net the refactor in Step 3 must not break, confirmed green both before and after.

- [ ] **Step 3: Refactor `GherkinSuiteAttribute.cs`**

In `BuildFeatureSuite`'s per-case loop, replace `tags.Concat(scenarioCase.Tags.Select(StripTagPrefix)).Distinct()` with `scenarioCase.Tags` (already the full, stripped, deduplicated union from Task 1). Replace the earlier `.Select(StripTagPrefix)` call (the one building the `tags` local used by the outline-expansion-failure fallback) with `ScenarioStepListBuilder.StripTagPrefix`. Delete `GherkinSuiteAttribute`'s own private `StripTagPrefix` method.

- [ ] **Step 4: Run the same filter as Step 2 again to verify nothing broke**

Expected: PASS, identical results.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "refactor: GherkinSuiteAttribute reads Category tags from PickleScenarioCase.Tags instead of recomputing them"
```

---

### Task 3: Tag-scoped hook filtering, wired through `ScenarioRunner`

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs`
- Modify: `Editor/Execution/ScenarioRunner.cs:132,165,239` (the three `hooks.Run{Before,After}Scenario(container, ...)` call sites)
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

This task changes an `internal` signature and its only callers together, so every commit in this task leaves the project compiling (splitting it would leave a build-broken commit in between).

**Interfaces:**
- Produces:
  - `BeforeScenarioAttribute(params string[] tags)` / `AfterScenarioAttribute(params string[] tags)`, each exposing `IReadOnlyList<string> Tags` (every entry run through `ScenarioStepListBuilder.StripTagPrefix`).
  - `HookRegistry.AddBeforeScenario(MethodInfo method, IReadOnlyList<string> tags = null)` / `AddAfterScenario(...)` - `tags` entries are stripped the same way; `null`/omitted means "no filter, always runs."
  - `public IEnumerator RunBeforeScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags = null)` / `RunAfterScenario(...)` (existing public surface, `scenarioTags` added with a default so today's no-arg call sites keep compiling).
  - `internal IEnumerator RunBeforeScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)` / `RunAfterScenario(...)` - `scenarioTags` is **not** optional here.
- Consumes: `ScenarioStepListBuilder.StripTagPrefix` (Task 1), `PickleScenarioCase.Tags` (Task 1, already the full union) at the `ScenarioRunner.cs` call sites.

- [ ] **Step 1: Write the failing tests**

In `HookRegistryTests.cs`, add a tagged fixture alongside the existing `FakeHooks`:

```csharp
[PickleIgnore]
class TaggedHooks
{
    public static List<string> Calls = new();
    [BeforeScenario] public void Untagged() => Calls.Add("untagged");
    [BeforeScenario("ui")] public void UiOnly() => Calls.Add("ui");
    [BeforeScenario("ui", "smoke")] public void UiOrSmoke() => Calls.Add("ui-or-smoke");
    [BeforeScenario("@needs-data")] public void NeedsDataOnly() => Calls.Add("needs-data");
}
```

```csharp
[Test]
public void RunBeforeScenario_WithScenarioTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect()
{
    TaggedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(TaggedHooks));

    var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
    while (e.MoveNext()) { }

    CollectionAssert.AreEquivalent(new[] { "untagged", "ui", "ui-or-smoke" }, TaggedHooks.Calls);
}

[Test]
public void RunBeforeScenario_WithNoMatchingScenarioTags_OnlyRunsTheUntaggedHooks()
{
    TaggedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(TaggedHooks));

    var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "other" });
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "untagged" }, TaggedHooks.Calls);
}

[Test]
public void RunBeforeScenario_WithNoScenarioTagsArgument_OnlyRunsTheUntaggedHooks_LikeBeforeThisFeatureExisted()
{
    TaggedHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(TaggedHooks));

    var e = registry.RunBeforeScenario(new ScenarioContainer());
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "untagged" }, TaggedHooks.Calls);
}

[Test]
public void BeforeScenarioAttribute_StripsALeadingAtFromItsTags()
{
    var method = typeof(TaggedHooks).GetMethod(nameof(TaggedHooks.NeedsDataOnly));
    var attribute = method.GetCustomAttribute<BeforeScenarioAttribute>();
    Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
}

[Test]
public void AddBeforeScenario_WithExplicitTags_OnlyRunsWhenAScenarioTagMatches()
{
    FakeHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.AddBeforeScenario(typeof(FakeHooks).GetMethod(nameof(FakeHooks.Before)), new[] { "ui" });

    var miss = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "other" });
    while (miss.MoveNext()) { }
    Assert.IsEmpty(FakeHooks.Calls);

    var hit = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
    while (hit.MoveNext()) { }
    Assert.AreEqual(new[] { "before" }, FakeHooks.Calls);
}
```

In `ScenarioRunnerTests.cs`, add a `RecordingBefore` method to the existing `ExplicitHooks` fixture (`public void RecordingBefore() => Calls.Add("before");`) and two tests:

```csharp
[Test]
public void Run_OnlyRunsATaggedBeforeHook_WhenTheScenariosTagsMatch_AndSkipsANonMatchingAfterHook()
{
    ExplicitHooks.Calls.Clear();
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui" });
    var hooks = new HookRegistry();
    hooks.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingBefore)), new[] { "ui" });
    hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingAfter)), new[] { "smoke" });

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

    Assert.AreEqual(new[] { "before" }, ExplicitHooks.Calls);
}

[Test]
public void Run_RunsATaggedAfterHook_WhenTheScenariosTagsMatch_EvenWhenNoBeforeHookDoes()
{
    ExplicitHooks.Calls.Clear();
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "smoke" });
    var hooks = new HookRegistry();
    hooks.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingBefore)), new[] { "ui" });
    hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingAfter)), new[] { "smoke" });

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

    Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
}
```

- [ ] **Step 2: Run the new tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "TaggedHooks|RunBeforeScenario_With|BeforeScenarioAttribute_Strips|AddBeforeScenario_WithExplicitTags|Run_OnlyRunsATaggedBeforeHook|Run_RunsATaggedAfterHook"`
Expected: FAIL to compile (`BeforeScenarioAttribute`/`AfterScenarioAttribute` take no arguments yet; `RunBeforeScenario`/`AddBeforeScenario` don't accept a tags parameter yet).

- [ ] **Step 3: Implement in `HookRegistry.cs`**

Add `using System.Linq;`. Give both attributes a `Tags` property and constructor:

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeScenarioAttribute : Attribute
{
    public IReadOnlyList<string> Tags { get; }
    public BeforeScenarioAttribute(params string[] tags) =>
        Tags = (tags ?? Array.Empty<string>()).Select(ScenarioStepListBuilder.StripTagPrefix).ToArray();
}
```

(same shape for `AfterScenarioAttribute`). Add a private `readonly struct HookEntry` pairing `MethodInfo Method` and `IReadOnlyList<string> Tags`; change `_beforeHooks`/`_afterHooks` from `List<MethodInfo>` to `List<HookEntry>`. In `ScanMethod`, replace the `IsDefined` checks with `GetCustomAttribute<BeforeScenarioAttribute>()`/`GetCustomAttribute<AfterScenarioAttribute>()` and add a `HookEntry` carrying that attribute's `Tags` when found.

`AddBeforeScenario`/`AddAfterScenario` gain a second parameter: `(MethodInfo method, IReadOnlyList<string> tags = null)`, adding `new HookEntry(method, (tags ?? Array.Empty<string>()).Select(ScenarioStepListBuilder.StripTagPrefix).ToArray())`.

`RunBeforeScenario`/`RunAfterScenario` (public) gain `IReadOnlyList<string> scenarioTags = null`, passed through to `RunAndRethrow`. The internal overloads gain the same parameter **without** a default, inserted before `failures`: `RunBeforeScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)`.

`RunAndRethrow` and `RunHooks` both gain an `IReadOnlyList<string> scenarioTags` parameter (threaded through from the public/internal callers down to `RunHooks`). In `RunHooks`, iterate `List<HookEntry>` instead of `List<MethodInfo>`; for each `entry`, skip it (`continue`) when `!Matches(entry.Tags, scenarioTags)`, otherwise use `entry.Method` wherever the loop body used `method` before. Add:

```csharp
private static bool Matches(IReadOnlyList<string> hookTags, IReadOnlyList<string> scenarioTags) =>
    hookTags.Count == 0 || hookTags.Any(t => scenarioTags.Contains(t));
```

`scenarioTags` is never null at this point (the public overloads default it to `Array.Empty<string>()` before it reaches `RunAndRethrow`/`RunHooks`).

- [ ] **Step 4: Update the three call sites in `ScenarioRunner.cs`**

`ScenarioRunner.cs:132` (inside `Cleanup()`), `:165` (the before-hook run), and `:239` (the normal after-hook run) each call the internal 3-argument `RunBeforeScenario`/`RunAfterScenario`. Pass `scenarioCase.Tags` as the new middle argument at all three (each site already has `scenarioCase` in scope via closure or parameter). This is required for the project to compile at all, since Step 3 removed the internal overloads' default.

- [ ] **Step 5: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `HookRegistryTests`/`ScenarioRunnerTests` fixtures with no filter to confirm no regression.
Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/HookRegistryTests.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: tag-scoped BeforeScenario/AfterScenario hooks"
```

---

### Task 4: ADR and architecture docs

**Files:**
- Create: `docs/adr/0014-tag-scoped-hooks.md`
- Modify: `docs/adr/README.md` (add the row to the index table)
- Modify: `docs/ARCHITECTURE.md` (the existing `HookRegistry` bullet, currently describing unconditional hook execution)

No new tests - this task is documentation only, recording the decision Tasks 1-3 already implemented and verified.

- [ ] **Step 1: Write `docs/adr/0014-tag-scoped-hooks.md`**

Follow the existing four-part format (see `docs/adr/0010-mandatory-reason-to-disable-a-step-or-hook.md`): **Context** (the hand-rolled-tag-check pain point from the board card), **Decision** (the attribute shape, OR semantics, full feature+scenario+case tag union, untagged-hooks-stay-global default - summarizing this plan's spec), **Consequences** (existing hooks are unaffected; `PickleScenarioCase.Tags`'s meaning widened; a hook can now be skipped per scenario without hand-rolled `TestContext` checks), **References** (the spec at `docs/superpowers/specs/2026-11-17-tag-scoped-hooks-design.md` and the board card at `Pickle/boards/backlog/in-progress/tag-scoped-hooks.md`).

- [ ] **Step 2: Add the row to `docs/adr/README.md`'s index table**

`| [0014](0014-tag-scoped-hooks.md) | Tag-scoped BeforeScenario/AfterScenario hooks | Accepted |`

- [ ] **Step 3: Update the `HookRegistry` bullet in `docs/ARCHITECTURE.md`**

Amend the existing sentence ("scans for `[BeforeScenario]`/`[AfterScenario]` methods... and runs them against a scenario's container") to note that a hook can be scoped to one or more tags and is skipped for a scenario that carries none of them, untagged hooks running unconditionally as before.

- [ ] **Step 4: Commit**

```bash
git add docs/adr/0014-tag-scoped-hooks.md docs/adr/README.md docs/ARCHITECTURE.md
git commit -m "docs: record the tag-scoped-hooks ADR and update the hooks architecture note"
```
