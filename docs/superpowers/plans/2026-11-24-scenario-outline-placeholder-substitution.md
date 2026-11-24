# Scenario Outline Placeholder Substitution Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make Scenario Outline `<col>` substitution reach data table cells, doc strings, and the scenario's own title; stop it from touching Feature-level Background steps; and leave an unmatched `<token>` as literal text instead of throwing.

**Architecture:** `ScenarioStepListBuilder.Substitute`'s inline regex logic becomes one shared `Replace(text, row)` helper, reused for step text, every `PickleDataTable` cell, `PickleStep.DocString`, and (at the `Build` call site) the outline's title before `BuildName` appends its suffix. `Replace` returns the literal matched text for an unmatched placeholder instead of throwing, which makes `PickleOutlinePlaceholderException` dead - it and `GherkinSuiteAttribute`'s catch block for it are deleted. `Build`'s per-row case construction skips `Substitute` for the leading `feature.Background.Count` entries of its already-keyword-resolved step list, so Feature-level Background steps are never substituted (Rule-level Background remains out of scope - see the follow-up card in Task 7).

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Execution`/`Editor.Parsing` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-24-scenario-outline-placeholder-substitution-design.md`

## Global Constraints

- `<col>` substitution must reach step text (unchanged), every `PickleDataTable` cell, `PickleStep.DocString` content, and the outline's own scenario title - all through one shared `Replace` helper, not four separate implementations.
- An unmatched `<token>` (no matching Examples column) is left as the literal text `<token>` (including the angle brackets) everywhere `Replace` runs - never an exception.
- A Feature-level Background step (the entries `feature.Background` contributes to `Build`'s combined step list) is never substituted, regardless of what any outline below it defines. Rule-level Background steps are explicitly out of scope for this plan (ADR 0006 already flattens them into `scenario.Steps` before `Build` can tell them apart - see Task 7's follow-up card).
- Keyword resolution (`ResolveKeywords`) must keep seeing the combined Background+scenario step list together, unchanged - only the later substitution step is split by position. `Build_ResolvesAScenarioSStepAcrossTheBackgroundBoundary` must keep passing.
- `PickleOutlinePlaceholderException`, `GherkinSuiteAttribute`'s `catch (PickleOutlinePlaceholderException e)` block, and its `OUTLINE_ERROR_SUFFIX` constant are deleted outright once nothing throws the exception - not left as unused dead code.
- New ADR `docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md`, explicitly superseding the "missing outline column becomes one failing test" clause of `docs/adr/0007-isolate-bad-features-to-one-failing-test.md` (whose Status line is amended to note the partial supersession; its parse-failure isolation decision is unchanged).
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.

## Review Focus

- **An unmatched placeholder inside a data table cell** (not just step text) must come back literal, not throw. Owned by Task 2.
- **A row's own Examples block only having some of the outline's columns** (the existing two-Examples-blocks-with-different-headers shape) must still substitute correctly into a table cell/doc string using only that row's own dictionary. Owned by Task 2.
- **A Feature-level Background step whose text happens to contain `<col>` matching the very outline column below it** must stay completely unsubstituted - not "substituted and happened to match," genuinely skipped. Owned by Task 4.
- **Keyword resolution across the Background/scenario boundary must survive the Task 4 restructuring unchanged** - `Build_ResolvesAScenarioSStepAcrossTheBackgroundBoundary` is rerun, not just trusted. Owned by Task 4.
- **An outline whose unmatched placeholder previously produced the one-failing-placeholder-test fallback** must now build as a normal scenario test (correct test count, no `(invalid Scenario Outline)` suffix) that fails at *invocation* time as an ordinary undefined-step failure, not at *build* time. Owned by Task 5.

---

### Task 1: Shared `Replace` helper; unmatched placeholder becomes literal text

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Produces: `private static string Replace(string text, IReadOnlyDictionary<string, string> row)` - replaces every `<col>` in `text` with `row[col]`, or leaves `<col>` as literal text when `row` has no such key.
- Consumes: nothing new.

- [ ] **Step 1: Write the failing test, and update the now-obsolete throwing test**

Replace `Build_ThrowsPickleOutlinePlaceholderException_WhenRowMissingAReferencedColumn` with:

```csharp
[Test]
public void Build_LeavesAnUnmatchedPlaceholder_AsLiteralText()
{
    var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "other" }, rows: new[] { Row("5") });
    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
    Assert.AreEqual("the player has <amount> gold", cases[0].Steps[0].Text);
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Build_LeavesAnUnmatchedPlaceholder_AsLiteralText"`
Expected: FAIL (`PickleOutlinePlaceholderException` is still thrown).

- [ ] **Step 3: Implement `Replace` in `ScenarioStepListBuilder.cs`**

```csharp
private static string Replace(string text, IReadOnlyDictionary<string, string> row) =>
    PlaceholderPattern.Replace(text, match =>
        row.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
```

Change `Substitute`'s step-text line from the inline `PlaceholderPattern.Replace(...)` (with its `throw new PickleOutlinePlaceholderException(column)` branch) to `var text = Replace(step.Text, row);`. Leave the rest of `Substitute` (the `step.Table`/`step.DocString` pass-through) for Task 2. Do not delete `PickleOutlinePlaceholderException` yet - it becomes unused here but is still a valid type until Task 5 removes its only remaining reference (`GherkinSuiteAttribute`'s catch block).

- [ ] **Step 4: Run the test to verify it passes**

Run the same filter as Step 2.
Expected: PASS. Also run the full `ScenarioStepListBuilderTests` fixture (no filter) to confirm no regression.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "fix: leave an unmatched Scenario Outline placeholder as literal text instead of throwing"
```

---

### Task 2: `Substitute` reaches data table cells and doc strings

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Consumes: `Replace(string, IReadOnlyDictionary<string, string>)` (Task 1).
- Produces: `Substitute(PickleStep, IReadOnlyDictionary<string, string>)` now also substitutes `step.Table`'s cells and `step.DocString`, via the same `Replace` helper (no signature change).

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Build_SubstitutesPlaceholders_IntoDataTableCells()
{
    var step = new PickleStep("Given", "the wallet contains", new PickleDataTable(new[] { (IReadOnlyList<string>)new[] { "gold", "<amount>" } }), null);
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
    var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows));

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("5", cases[0].Steps[0].Table.Rows[0][1]);
}

[Test]
public void Build_SubstitutesPlaceholders_IntoDocStrings()
{
    var step = new PickleStep("Given", "the payload is", null, "{\"amount\": <amount>}");
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
    var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows));

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("{\"amount\": 5}", cases[0].Steps[0].DocString);
}

[Test]
public void Build_LeavesAnUnmatchedPlaceholder_AsLiteralText_InADataTableCell()
{
    var step = new PickleStep("Given", "the wallet contains", new PickleDataTable(new[] { (IReadOnlyList<string>)new[] { "gold", "<amount>" } }), null);
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["other"] = "5" } };
    var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "other" }, rows));

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("<amount>", cases[0].Steps[0].Table.Rows[0][1]);
}
```

No new test helper needed - each row dictionary is constructed inline to avoid any ambiguity with the existing `Row(params string[] values)` helper (which returns a plain `string[]`, used by the `OutlineScenario` helper, not a dictionary).

- [ ] **Step 2: Run them to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Build_SubstitutesPlaceholders_IntoDataTableCells|Build_SubstitutesPlaceholders_IntoDocStrings|Build_LeavesAnUnmatchedPlaceholder_AsLiteralText_InADataTableCell"`
Expected: FAIL (`cases[0].Steps[0].Table`/`.DocString` still hold the unsubstituted literal `<amount>` for the first two; the third currently passes already since nothing substitutes tables at all yet - confirm it still asserts the intended literal once Step 3 lands, so it continues to guard the unmatched case once table substitution exists).

- [ ] **Step 3: Implement in `ScenarioStepListBuilder.cs`**

```csharp
private static PickleStep Substitute(PickleStep step, IReadOnlyDictionary<string, string> row)
{
    var text = Replace(step.Text, row);
    var table = step.Table == null
        ? null
        : new PickleDataTable(step.Table.Rows
            .Select(r => (IReadOnlyList<string>)r.Select(cell => Replace(cell, row)).ToList())
            .ToList());
    var docString = step.DocString == null ? null : Replace(step.DocString, row);
    return new PickleStep(step.Keyword, text, table, docString);
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `ScenarioStepListBuilderTests` fixture with no filter.
Expected: PASS, no regression.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "fix: substitute Scenario Outline placeholders into data table cells and doc strings"
```

---

### Task 3: `BuildName` substitutes the outline's own title

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Consumes: `Replace` (Task 1).
- Produces: no signature change - `Build`'s call to `BuildName` now passes an already-substituted title.

- [ ] **Step 1: Write the failing test**

```csharp
[Test]
public void Build_SubstitutesPlaceholders_IntoTheScenarioOutlinesOwnTitle()
{
    var scenario = OutlineScenario("the player has gold", columns: new[] { "n" }, rows: new[] { Row("3") });
    scenario = new PickleScenario("Eat <n> coins", scenario.Steps, scenario.Tags, scenario.Examples);

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("Eat 3 coins (n: 3)", cases[0].TestName);
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Build_SubstitutesPlaceholders_IntoTheScenarioOutlinesOwnTitle"`
Expected: FAIL (`cases[0].TestName` is `"Eat <n> coins (n: 3)"`, literal `<n>` still in the title).

- [ ] **Step 3: Implement in `ScenarioStepListBuilder.cs`**

In `Build`'s outline loop, change the `BuildName` call from `BuildName(scenario.Name, scenario.Examples.Columns, row)` to `BuildName(Replace(scenario.Name, row), scenario.Examples.Columns, row)`. `BuildName` itself is unchanged.

- [ ] **Step 4: Run the test to verify it passes**

Run the same filter as Step 2, then the full `ScenarioStepListBuilderTests` fixture with no filter.
Expected: PASS, no regression.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "fix: substitute Scenario Outline placeholders into the outline's own scenario title"
```

---

### Task 4: Exclude Feature-level Background steps from substitution

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Consumes: `Substitute` (Tasks 1-2).
- Produces: no signature change - `Build`'s per-row case construction skips `Substitute` for the leading `feature.Background.Count` entries.

- [ ] **Step 1: Write the failing test**

```csharp
[Test]
public void Build_NeverSubstitutesPlaceholders_IntoFeatureLevelBackgroundSteps()
{
    var feature = new PickleFeature("F", new[] { Step("the board shows <amount>") }, Array.Empty<PickleScenario>());
    var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" }, rows: new[] { Row("5") });

    var cases = ScenarioStepListBuilder.Build(feature, scenario);

    Assert.AreEqual("the board shows <amount>", cases[0].Steps[0].Text, "the Background step must stay literal");
    Assert.AreEqual("the player has 5 gold", cases[0].Steps[1].Text, "the outline's own step must still substitute");
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Build_NeverSubstitutesPlaceholders_IntoFeatureLevelBackgroundSteps"`
Expected: FAIL (the Background step is `"the board shows 5"` - substituted when it shouldn't be).

- [ ] **Step 3: Implement in `ScenarioStepListBuilder.cs`**

In `Build`, change:

```csharp
var rowSteps = steps.Select(step => Substitute(step, row)).ToList();
```

to:

```csharp
var backgroundCount = feature.Background.Count;
var rowSteps = steps.Select((step, index) => index < backgroundCount ? step : Substitute(step, row)).ToList();
```

`steps` is still the single `ResolveKeywords(feature.Background.Concat(scenario.Steps).ToList())` call already above this loop - unchanged.

- [ ] **Step 4: Run the test to verify it passes**

Run the same filter as Step 2, then the full `ScenarioStepListBuilderTests` fixture with no filter - specifically confirm `Build_ResolvesAScenarioSStepAcrossTheBackgroundBoundary` and `Build_PrependsBackgroundSteps` still pass unchanged (keyword resolution must still span the boundary; only substitution was split by position).
Expected: PASS, no regression.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "fix: never substitute Scenario Outline placeholders into Feature-level Background steps"
```

---

### Task 5: Remove the dead outline-placeholder exception path; replace its tests

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `PickleOutlinePlaceholderException` no longer exists; `ScenarioStepListBuilder.Build` never throws for an outline-expansion reason.

- [ ] **Step 1: Write the replacement tests, and remove the two obsolete ones**

Delete `BuildFrom_OutlineExpansionFailure_StillTagsTheFallbackTestWithFeatureAndScenarioTags` (lines ~127-139) outright - Category tagging for a normally-built case is already covered by `BuildFrom_AddsFeatureTagsToEveryScenarioAsCategories`, and there is no more fallback test for this scenario to tag.

Replace `BuildFrom_AnOutlineWithAMissingColumn_BecomesOneFailingTest_WithoutBreakingOtherFeatures` (lines ~260-292) with two focused tests:

```csharp
[Test]
public void BuildFrom_AnOutlineWithAnUnmatchedPlaceholder_BuildsANormalTest_ThatFailsAsAnUndefinedStepWhenInvoked()
{
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: Broken outline\n" +
        "  Scenario Outline: Bad column\n    Given step <missing>\n    Examples:\n      | v |\n      | 1 |\n" +
        "  Scenario: Fine in the same file\n    Given step one\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var suite = suites.Single(s => s.Name == "Broken outline");

        Assert.AreEqual(2, suite.Tests.Count);
        Assert.IsTrue(suite.Tests.Any(t => t.Name == "Fine in the same file"));
        var outlineTest = (TestMethod)suite.Tests.Single(t => t.Name == "Bad column (v: 1)");

        var enumerator = (IEnumerator)outlineTest.Method.MethodInfo.Invoke(null, outlineTest.parms.OriginalArguments);
        var thrown = Assert.Throws<PickleMissingStepException>(() => { while (enumerator.MoveNext()) { } });
        StringAssert.Contains("missing", thrown.Message);
    }
    finally { DeleteTempFeature(featurePath); }
}

[Test]
public void BuildFrom_AnOutlineWithABackgroundPlaceholder_LeavesItLiteral_AndFailsAsAnUndefinedStepWhenInvoked()
{
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: Broken background placeholder\n  Background:\n    Given step <nope>\n" +
        "  Scenario Outline: Outline\n    Given step one\n    Examples:\n      | v |\n      | 1 |\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var test = (TestMethod)suites.Single(s => s.Name == "Broken background placeholder").Tests.Single();

        var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
        var thrown = Assert.Throws<PickleMissingStepException>(() => { while (enumerator.MoveNext()) { } });
        StringAssert.Contains("nope", thrown.Message);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

Add `using HamerSoft.Pickle.Editor.Discovery;` to `GherkinSuiteAttributeTests.cs` if not already present (for `PickleMissingStepException`).

- [ ] **Step 2: Run the new tests to verify they fail to compile or fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "BuildFrom_AnOutlineWithAnUnmatchedPlaceholder_BuildsANormalTest_ThatFailsAsAnUndefinedStepWhenInvoked|BuildFrom_AnOutlineWithABackgroundPlaceholder_LeavesItLiteral_AndFailsAsAnUndefinedStepWhenInvoked"`
Expected: FAIL - `ScenarioStepListBuilder.Build` still throws `PickleOutlinePlaceholderException` before either test's `BuildFrom` call returns (the exception currently escapes `BuildFrom` uncaught only because... actually it's caught and turned into the one-failing-placeholder-test fallback, so `suite.Tests.Count` is `2` already by luck for the first test but the test's `Name` is `"Bad column (invalid Scenario Outline)"`, not `"Bad column (v: 1)"`, and invoking it throws `AssertionException` via `FailWithParseError`, not `PickleMissingStepException`). Confirm the failure is the name/exception-type mismatch, not a crash.

- [ ] **Step 3: Implement in `ScenarioStepListBuilder.cs` and `GherkinSuiteAttribute.cs`**

Delete the `PickleOutlinePlaceholderException` class from `ScenarioStepListBuilder.cs` entirely.

In `GherkinSuiteAttribute.cs`, delete the `OUTLINE_ERROR_SUFFIX` constant and the whole `catch (PickleOutlinePlaceholderException e) { ... continue; }` block from `BuildFeatureSuite`'s per-scenario loop, leaving just:

```csharp
var cases = ScenarioStepListBuilder.Build(feature, scenario);
foreach (var scenarioCase in cases)
{
    ...
}
```

(the `try`/`catch` around the `ScenarioStepListBuilder.Build(feature, scenario)` call is removed along with it - nothing it builds can throw an outline-expansion exception anymore). The `catch (PickleParseException e)` block in `BuildFrom` is untouched.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, then the full `GherkinSuiteAttributeTests` and `ScenarioStepListBuilderTests` fixtures with no filter to confirm no regression.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "fix: delete the now-dead outline-placeholder exception path and fallback test"
```

---

### Task 6: ADR 0019 and documentation updates

**Files:**
- Create: `docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md`
- Modify: `docs/adr/0007-isolate-bad-features-to-one-failing-test.md` (Status line)
- Modify: `docs/adr/README.md` (index table)
- Modify: `docs/ARCHITECTURE.md` (the "One failing placeholder test beats one crashed suite" bullet)

No new tests - this task is documentation only, recording the decision Tasks 1-5 already implemented and verified.

- [ ] **Step 1: Write `docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md`**

Follow the existing four-part format (see `docs/adr/0007-isolate-bad-features-to-one-failing-test.md` for the sibling decision it amends). **Context**: the gap-analysis finding that Pickle's outline substitution didn't reach data tables/doc strings/the scenario title, substituted into Background steps it shouldn't, and treated an unmatched placeholder as a hard error where the Gherkin spec and every other Cucumber implementation leave it literal. **Decision**: substitution now reaches step text, table cells, doc strings, and the outline's title via one shared helper; Feature-level Background steps are excluded; an unmatched placeholder is left as literal text, never an exception - `PickleOutlinePlaceholderException` is removed. **Consequences**: an outline with a typo'd column no longer fails at build time with a dedicated message - it builds normally and fails at invocation time as an ordinary undefined-step failure, same as upstream Cucumber; Rule-level Background steps are *not* covered (separate follow-up card, Task 7). **References**: the spec at `docs/superpowers/specs/2026-11-24-scenario-outline-placeholder-substitution-design.md` and ADR 0007 (which this partially supersedes).

- [ ] **Step 2: Amend ADR 0007's Status line**

Change `**Status:** Accepted` to `**Status:** Partially superseded by [0019](0019-leave-unmatched-scenario-outline-placeholders-literal.md) (the outline-placeholder clause only; the parse-failure isolation decision is unchanged and still Accepted)`.

- [ ] **Step 3: Add the row to `docs/adr/README.md`'s index table**

`| [0019](0019-leave-unmatched-scenario-outline-placeholders-literal.md) | Leave unmatched Scenario Outline placeholders as literal text | Accepted |`

Also update ADR 0007's own row in the same table to show its new partially-superseded status.

- [ ] **Step 4: Update the `docs/ARCHITECTURE.md` bullet**

Amend "One failing placeholder test beats one crashed suite" so it no longer claims a missing-column outline placeholder becomes a failing test - only a feature file that fails to parse does now. Note that an outline with an unmatched placeholder builds normally and fails later as an ordinary undefined-step failure if nothing binds to the literal text.

- [ ] **Step 5: Commit**

```bash
git add docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md docs/adr/0007-isolate-bad-features-to-one-failing-test.md docs/adr/README.md docs/ARCHITECTURE.md
git commit -m "docs: record ADR 0019 and amend ADR 0007 for the outline-placeholder literal-passthrough decision"
```

---

### Task 7: Open the Rule-level Background follow-up card

**Files:** none (board housekeeping via the `dnj` CLI, not a code change)

No tests - this task only records the deferred scope on the board.

- [ ] **Step 1: Create the card**

```bash
dnj new card "Exclude Rule-level Background steps from Outline placeholder substitution" -b backlog -p low
```

- [ ] **Step 2: Fill in its Behaviour section**

State that ADR 0006 flattens a `Rule`'s own Background steps into `scenario.Steps` during parsing (`GherkinDocumentLoader.MapScenario`), so by the time `ScenarioStepListBuilder.Build` runs they're indistinguishable from the scenario's own steps - Task 4 of this plan only excludes the separable Feature-level case. Note that fixing this needs new API surface on `PickleScenario` (e.g. a boundary count), weighed against ADR 0006's goal of keeping Rule-awareness out of everything downstream of parsing - reference `docs/superpowers/specs/2026-11-24-scenario-outline-placeholder-substitution-design.md`.

- [ ] **Step 3: Link it to this group's hub card**

```bash
dnj link add exclude-rule-level-background-steps-from-outline-placeholder-substitution relates-to substitute-scenario-outline-placeholders-into-tables-and-doc-strings -b backlog
```

(adjust the new card's slug to whatever `dnj new card` actually assigns, confirmed by `dnj list` before linking.)

- [ ] **Step 4: Commit**

```bash
git add Pickle/boards/backlog/
git commit -m "dnj: open a follow-up card for Rule-level Background placeholder substitution"
```
