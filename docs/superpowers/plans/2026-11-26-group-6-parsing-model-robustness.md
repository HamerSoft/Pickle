# Group 6: parsing-model robustness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix three independent parsing-model gaps - feature-less files, doc string media type loss, and Rule-level Background steps still receiving Scenario Outline placeholder substitution.

**Architecture:** Each fix is additive to the existing parsing/execution pipeline (`GherkinDocumentLoader` -> `PickleDocumentModel` -> `ScenarioStepListBuilder` -> `ArgumentExtractor`). No existing public constructor signature loses a parameter; new fields are appended with defaults so every existing call site keeps compiling.

**Tech Stack:** C#, NUnit, the vendored `Gherkin.dll` (33.1.0) parser.

**Spec:** `docs/superpowers/specs/2026-11-26-group-6-parsing-model-robustness-design.md`

## Global Constraints

- Never change the parameter order or remove a parameter from `PickleStep`'s or `PickleScenario`'s existing constructor - append new parameters with defaults only (design doc, Decisions).
- `PickleStep.DocString` keeps its existing type and behavior unchanged for every existing call site (design doc, Non-goals).
- New ADRs are numbered sequentially starting at 0032 and are never renumbered; a superseded ADR's body is untouched - only its Status line changes (`docs/adr/README.md`).
- A `.feature` file that fails to actually parse (e.g. a bare `Scenario:` with no `Feature:` line) keeps producing a `PickleParseException`, isolated to one failing test (ADR 0007) - unchanged by this plan.
- Every new file (the three ADRs) needs a hand-authored `.meta` using the existing `TextScriptImporter` shape with a fresh unique GUID (safe for plain text/markdown per project convention - see a sibling `docs/adr/*.md.meta`).

## Review Focus

- A step declares a trailing `PickleDocString` parameter but the step has no doc string at all - must throw `PickleStepArgumentMismatchException`, the same guard the existing `string` trailing case already has. Covered in Task 2, Step 7.
- A doc string's media type must never be run through placeholder substitution, even when the Examples row could coincidentally supply a value that looks like it - only `Content` substitutes, `MediaType` passes through unchanged. Covered in Task 2, Step 9.
- A `Scenario` that is not nested in any `Rule` must keep `RuleBackgroundStepCount == 0`, with all existing Feature-level Background/outline behavior unchanged (no regression from adding the new field). Covered in Task 3, Step 4.
- A feature-less file sitting alongside other valid `.feature` files in the same test assembly must not stop `BuildFrom` from building suites for the other files, and must not itself register as a failing test. Covered in Task 1, Step 6.
- A scenario with **both** a Feature-level Background step and its own Rule-level Background step must exclude both from substitution, not just one - the widened skip count is additive (`feature.Background.Count + scenario.RuleBackgroundStepCount`), not an either/or. Covered in Task 3, Step 7.

---

### Task 1: Feature-less feature files parse to an empty `PickleFeature`

**Files:**
- Modify: `Editor/Parsing/GherkinDocumentLoader.cs:17-28` (`Load`)
- Modify: `docs/ARCHITECTURE.md` (Parsing section, the `PickleFeature` bullet)
- Test: `Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: `Gherkin.Parser.Parse(string) : GherkinDocument` (vendored; `GherkinDocument.Feature` is `null` for an empty/whitespace-only/comments-only file - verified directly against `Plugins/Gherkin.dll`).
- Produces: `GherkinDocumentLoader.Load(string) : PickleFeature` keeps its existing signature; callers (`GherkinSuiteAttribute.BuildFrom`) are unchanged.

- [ ] **Step 1: Write the failing tests in `GherkinDocumentLoaderTests`**

```csharp
[TestCase("")]
[TestCase("   \n\n  ")]
[TestCase("# just a comment\n# another one\n")]
public void Load_ReturnsAnEmptyFeature_ForAFeatureLessFile(string content)
{
    var feature = LoadText(content);
    Assert.IsNull(feature.Name);
    Assert.AreEqual(0, feature.Background.Count);
    Assert.AreEqual(0, feature.Scenarios.Count);
    Assert.AreEqual(0, feature.Tags.Count);
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test --filter Load_ReturnsAnEmptyFeature_ForAFeatureLessFile` (or the project's Unity Test Runner equivalent)
Expected: FAIL with a `NullReferenceException` surfaced as a `PickleParseException` (today's accidental path), not the asserted empty feature.

- [ ] **Step 3: Implement the `Load` change in `GherkinDocumentLoader.cs`**

```csharp
public static PickleFeature Load(string absoluteFilePath)
{
    try
    {
        var document = new Parser().Parse(absoluteFilePath);
        return document.Feature == null
            ? new PickleFeature(null, new List<PickleStep>(), new List<PickleScenario>())
            : MapFeature(document.Feature);
    }
    catch (Exception ex)
    {
        throw new PickleParseException(absoluteFilePath, ex.Message);
    }
}
```

- [ ] **Step 4: Run it to verify it passes**

Run: same filter as Step 2
Expected: PASS

- [ ] **Step 5: Write the failing end-to-end test in `GherkinSuiteAttributeTests`**

Matches the exact `WriteTempFeature`/`BuildFrom`/`TypeWrapper` mechanics the neighboring tests in this file already use (e.g. `BuildFrom_ReturnsOneSuitePerFeatureFile_WithOneTestPerScenario`, `BuildFrom_ProducesAFailingPlaceholderTest_ForAMalformedFeatureFile`):

```csharp
[Test]
public void BuildFrom_AFeatureLessFile_ContributesAnEmptySuite_AlongsideOtherFiles_WithNoFailingTests()
{
    var featureLessPath = WriteTempFeature(typeof(MarkerForTest).Assembly, "# just a stub, no Feature yet\n");
    var validPath = WriteTempFeature(typeof(MarkerForTest).Assembly, "Feature: F\n  Scenario: One\n    Given step one\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();

        Assert.IsTrue(suites.Any(s => s.Tests.Count == 0), "the feature-less file's suite has no tests");
        var validSuite = suites.Single(s => s.Name == "F");
        Assert.AreEqual(1, validSuite.Tests.Count);
    }
    finally
    {
        DeleteTempFeature(featureLessPath);
        DeleteTempFeature(validPath);
    }
}
```

- [ ] **Step 6: Run it to verify it fails, confirm it passes once Step 3 lands**

This exercises the Review Focus item "a feature-less file alongside other valid files." No production code beyond Step 3 should be needed - if this test needs anything else to pass, that's a sign Step 3's fix is incomplete.

- [ ] **Step 7: Update `docs/ARCHITECTURE.md`'s `PickleFeature` bullet**

Add one clause noting a `.feature` file with no `Feature:` block (legal per the Gherkin spec) maps to an empty `PickleFeature` and contributes zero tests.

- [ ] **Step 8: Commit**

```bash
git add Editor/Parsing/GherkinDocumentLoader.cs Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs docs/ARCHITECTURE.md
git commit -m "fix: map a Feature-less .feature file to an empty PickleFeature instead of an NRE"
```

---

### Task 2: Preserve and bind a doc string's media type

**Files:**
- Modify: `Editor/Parsing/PickleDocumentModel.cs:81-99` (`PickleStep`); add `PickleDocString`
- Modify: `Editor/Parsing/GherkinDocumentLoader.cs:116-132` (`MapStep`)
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs:68-98` (`ResolveKeywords`, `Substitute`)
- Modify: `Editor/Discovery/ArgumentExtractor.cs:55-83` (`Extract`'s trailing-parameter check)
- Modify: `docs/ARCHITECTURE.md` (Parsing section, the `PickleStep` bullet)
- Test: `Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs`

**Interfaces:**
- Consumes: Task 1's unchanged `PickleFeature`/`PickleStep` shapes elsewhere in the file (no interaction).
- Produces: `PickleStep.DocStringMediaType : string` (nullable), `PickleDocString(string content, string mediaType)` with `.Content`/`.MediaType` - later tasks don't consume this, but it's the new public surface `ArgumentExtractor` and any step definition binds against.

- [ ] **Step 1: Write the failing test for the model/loader in `GherkinDocumentLoaderTests`**

```csharp
[Test]
public void Load_PreservesADocStringsMediaType()
{
    var feature = LoadText(
        "Feature: F\n  Scenario: S\n    Given a step\n      \"\"\"json\n      {\"a\":1}\n      \"\"\"\n");
    Assert.AreEqual("json", feature.Scenarios[0].Steps[0].DocStringMediaType);
}

[Test]
public void Load_DocStringMediaType_IsNull_WhenNoneIsWritten()
{
    var feature = LoadText(
        "Feature: F\n  Scenario: S\n    Given a step\n      \"\"\"\n      plain\n      \"\"\"\n");
    Assert.IsNull(feature.Scenarios[0].Steps[0].DocStringMediaType);
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: filtered to these two test names.
Expected: FAIL with a compile error (`DocStringMediaType` does not exist) until Step 3 lands.

- [ ] **Step 3: Add `DocStringMediaType` to `PickleStep` and the `PickleDocString` type in `PickleDocumentModel.cs`**

```csharp
public sealed class PickleStep
{
    public string Keyword { get; }
    public string Text { get; }
    public PickleDataTable Table { get; }
    public string DocString { get; }
    public string DocStringMediaType { get; }

    public PickleStep(string keyword, string text, PickleDataTable table, string docString, string docStringMediaType = null)
    {
        Keyword = keyword;
        Text = text;
        Table = table;
        DocString = docString;
        DocStringMediaType = docStringMediaType;
    }
}

public sealed class PickleDocString
{
    public string Content { get; }
    public string MediaType { get; }

    public PickleDocString(string content, string mediaType)
    {
        Content = content;
        MediaType = mediaType;
    }
}
```

- [ ] **Step 4: Update `GherkinDocumentLoader.MapStep` to read `ContentType`**

```csharp
private static PickleStep MapStep(Step step)
{
    PickleDataTable table = null;
    string docString = null;
    string docStringMediaType = null;

    switch (step.Argument)
    {
        case DataTable dataTable:
            table = MapDataTable(dataTable);
            break;
        case DocString docStringArgument:
            docString = docStringArgument.Content;
            docStringMediaType = docStringArgument.ContentType;
            break;
    }

    return new PickleStep(step.Keyword, step.Text, table, docString, docStringMediaType);
}
```

- [ ] **Step 5: Run the Step 1 tests to verify they pass**

Expected: PASS

- [ ] **Step 6: Write the failing test for `ArgumentExtractor` binding a `PickleDocString` parameter**

```csharp
// FakeSteps gains: public void GivenRichDocString(string name, PickleDocString doc) { }

[Test]
public void Extract_AppendsPickleDocString_WhenStepHasOneAndMethodExpectsPickleDocString()
{
    var binding = MakeBinding(@"a payload named (.*)", nameof(FakeSteps.GivenRichDocString));
    var args = ArgumentExtractor.Extract(binding,
        new PickleStep("Given", "a payload named cfg", null, "{\"a\":1}", "json"));
    var doc = (PickleDocString)args[1];
    Assert.AreEqual("{\"a\":1}", doc.Content);
    Assert.AreEqual("json", doc.MediaType);
}
```

- [ ] **Step 7: Write the failing test for the missing-doc-string guard (Review Focus item 1)**

```csharp
[Test]
public void Extract_ThrowsPickleStepArgumentMismatchException_WhenMethodExpectsPickleDocStringButStepHasNone()
{
    var binding = MakeBinding(@"a payload named (.*)", nameof(FakeSteps.GivenRichDocString));
    Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "a payload named cfg", null, null)));
}
```

- [ ] **Step 8: Run Steps 6-7's tests to verify they fail, then add the `PickleDocString` branch in `ArgumentExtractor.Extract`**

Add, alongside the existing `last == typeof(string)` branch (`Editor/Discovery/ArgumentExtractor.cs:69-77`):

```csharp
else if (last == typeof(PickleDocString))
{
    hasTrailing = true;
    if (step.DocString == null)
    {
        throw Mismatch(binding, step, "the method expects a doc string but the step has none");
    }
    trailing = new PickleDocString(step.DocString, step.DocStringMediaType);
}
```

Run Steps 6-7's tests again. Expected: PASS. Confirm the existing `Extract_AppendsDocString_WhenStepHasOneAndMethodExpectsString` test (plain `string` trailing parameter) still passes unchanged.

- [ ] **Step 9: Write the failing test proving the media type survives substitution unchanged (Review Focus item 2)**

```csharp
[Test]
public void Build_SubstitutesDocStringContent_ButNeverTheMediaType()
{
    var step = new PickleStep("Given", "the payload is", null, "{\"amount\": <amount>}", "json");
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
    var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows));

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("{\"amount\": 5}", cases[0].Steps[0].DocString);
    Assert.AreEqual("json", cases[0].Steps[0].DocStringMediaType);
}
```

- [ ] **Step 10: Run it to verify it fails, then thread `DocStringMediaType` through `ResolveKeywords` and `Substitute` in `ScenarioStepListBuilder.cs`**

Both existing `new PickleStep(...)` call sites in this file (`ResolveKeywords`'s loop body, `Substitute`'s return) must pass `step.DocStringMediaType` through unchanged as the new trailing constructor argument - neither method substitutes it (only `Content` goes through `Replace`).

- [ ] **Step 11: Run it to verify it passes**

Expected: PASS

- [ ] **Step 12: Update `docs/ARCHITECTURE.md`'s `PickleStep` bullet**

Note the doc-string's media type is preserved alongside its content, and that a step method can bind either the raw `string` (content only, unchanged) or a `PickleDocString` (content + media type) as its trailing parameter.

- [ ] **Step 13: Commit**

```bash
git add Editor/Parsing/PickleDocumentModel.cs Editor/Parsing/GherkinDocumentLoader.cs Editor/Execution/ScenarioStepListBuilder.cs Editor/Discovery/ArgumentExtractor.cs Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs docs/ARCHITECTURE.md
git commit -m "feat: preserve a doc string's media type and bind it via a new PickleDocString trailing parameter"
```

---

### Task 3: Exclude Rule-level Background steps from Scenario Outline placeholder substitution

**Files:**
- Modify: `Editor/Parsing/PickleDocumentModel.cs:31-47` (`PickleScenario`)
- Modify: `Editor/Parsing/GherkinDocumentLoader.cs:64-72` (`MapScenario`)
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs:46` (`Build`'s `backgroundCount`)
- Modify: `docs/ARCHITECTURE.md` (Parsing section, the `PickleScenario`/Rule bullets)
- Test: `Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: Task 2's `PickleStep` shape is unrelated here (no interaction beyond already-passing constructors).
- Produces: `PickleScenario.RuleBackgroundStepCount : int` (default `0`) - no later task reads it; it's consumed only by `ScenarioStepListBuilder.Build` in this same task.

- [ ] **Step 1: Write the failing test for `GherkinDocumentLoader.MapScenario` setting the count**

```csharp
[Test]
public void Load_SetsRuleBackgroundStepCount_ForAScenarioInsideARule_AndZeroOutsideOne()
{
    var feature = LoadText(
        "Feature: Rules\n" +
        "  Scenario: Top level\n    Given top step\n" +
        "  Rule: Some rule\n" +
        "    Background:\n      Given rule background one\n      Given rule background two\n" +
        "    Scenario: Inside rule\n      Given rule step\n");

    Assert.AreEqual(0, feature.Scenarios[0].RuleBackgroundStepCount, "top-level scenario has no Rule Background");
    Assert.AreEqual(2, feature.Scenarios[1].RuleBackgroundStepCount);
}
```

- [ ] **Step 2: Run it to verify it fails**

Expected: FAIL with a compile error (`RuleBackgroundStepCount` does not exist).

- [ ] **Step 3: Add `RuleBackgroundStepCount` to `PickleScenario` and set it in `MapScenario`**

```csharp
public sealed class PickleScenario
{
    public string Name { get; }
    public IReadOnlyList<PickleStep> Steps { get; }
    public IReadOnlyList<string> Tags { get; }
    public PickleExamples Examples { get; }
    public int RuleBackgroundStepCount { get; }

    public PickleScenario(string name, IReadOnlyList<PickleStep> steps, IReadOnlyList<string> tags,
        PickleExamples examples, int ruleBackgroundStepCount = 0)
    {
        Name = name;
        Steps = steps;
        Tags = tags;
        Examples = examples;
        RuleBackgroundStepCount = ruleBackgroundStepCount;
    }
}
```

`GherkinDocumentLoader.MapScenario` already receives `ruleBackground` as a parameter (empty for a top-level `Scenario`, the Rule's own Background steps for one nested in a `Rule` - see `Load`'s two call sites). No signature change is needed there: just change its `return new PickleScenario(scenario.Name, steps, tags, examples);` to pass `ruleBackground.Count` as the fifth argument.

- [ ] **Step 4: Run the Step 1 test to verify it passes, then add the non-regression check (Review Focus item 3)**

```csharp
[Test]
public void Load_RuleBackgroundStepCount_IsZero_ForAnOrdinaryTopLevelScenario()
{
    var feature = LoadText("Feature: F\n  Scenario: S\n    Given a step\n");
    Assert.AreEqual(0, feature.Scenarios[0].RuleBackgroundStepCount);
}
```

Run it; expected PASS without further changes (it's exercising the default parameter from Step 3).

- [ ] **Step 5: Write the failing test for the actual exclusion in `ScenarioStepListBuilderTests`**

Mirror the existing `Build_NeverSubstitutesPlaceholders_IntoFeatureLevelBackgroundSteps` test shape:

```csharp
[Test]
public void Build_NeverSubstitutesPlaceholders_IntoRuleLevelBackgroundSteps()
{
    var ruleBackgroundStep = Step("the board shows <amount>");
    var ownStep = Step("the player has <amount> gold");
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
    var scenario = new PickleScenario("Gold pickup", new[] { ruleBackgroundStep, ownStep },
        Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows), ruleBackgroundStepCount: 1);

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("the board shows <amount>", cases[0].Steps[0].Text, "the Rule Background step must stay literal");
    Assert.AreEqual("the player has 5 gold", cases[0].Steps[1].Text, "the outline's own step must still substitute");
}
```

This follows the same `new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ... } }` row-construction style `Build_SubstitutesPlaceholders_IntoDataTableCells` already uses in this file.

- [ ] **Step 6: Run it to verify it fails**

Expected: FAIL - `backgroundCount` in `Build` is still only `feature.Background.Count`, so the Rule Background step gets substituted.

- [ ] **Step 7: Widen `Build`'s skip count in `ScenarioStepListBuilder.cs`**

```csharp
var backgroundCount = feature.Background.Count + scenario.RuleBackgroundStepCount;
```

This is the one line named in the design doc; it already covers Review Focus item 5 (both layers excluded together) because the two counts simply add.

- [ ] **Step 8: Run the Step 5 test to verify it passes. Also add and run a test combining both layers (Review Focus item 5):**

```csharp
[Test]
public void Build_NeverSubstitutesPlaceholders_IntoEitherFeatureOrRuleLevelBackgroundSteps_WhenBothArePresent()
{
    var feature = new PickleFeature("F", new[] { Step("feature bg shows <amount>") }, Array.Empty<PickleScenario>());
    var ruleBackgroundStep = Step("rule bg shows <amount>");
    var ownStep = Step("the player has <amount> gold");
    var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
    var scenario = new PickleScenario("Gold pickup", new[] { ruleBackgroundStep, ownStep },
        Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows), ruleBackgroundStepCount: 1);

    var cases = ScenarioStepListBuilder.Build(feature, scenario);

    Assert.AreEqual("feature bg shows <amount>", cases[0].Steps[0].Text);
    Assert.AreEqual("rule bg shows <amount>", cases[0].Steps[1].Text);
    Assert.AreEqual("the player has 5 gold", cases[0].Steps[2].Text);
}
```

Expected: PASS (both committed together with Step 7's fix).

- [ ] **Step 9: Write the end-to-end test in `GherkinSuiteAttributeTests`**

Exactly mirrors `BuildFrom_AnOutlineWithABackgroundPlaceholder_LeavesItLiteral_AndFailsAsAnUndefinedStepWhenInvoked`'s mechanics (invoke the built test method's `IEnumerator`, expect `PickleMissingStepException` naming the literal placeholder), with the placeholder moved into a Rule-level Background instead of the Feature-level one:

```csharp
[Test]
public void BuildFrom_AnOutlineInsideARule_LeavesARuleLevelBackgroundPlaceholder_Literal()
{
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: Broken rule background placeholder\n" +
        "  Rule: R\n" +
        "    Background:\n      Given step <nope>\n" +
        "    Scenario Outline: Outline\n      Given step one\n      Examples:\n        | v |\n        | 1 |\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var test = (TestMethod)suites.Single(s => s.Name == "Broken rule background placeholder").Tests.Single();

        var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
        var thrown = Assert.Throws<PickleMissingStepException>(() => { while (enumerator.MoveNext()) { } });
        StringAssert.Contains("nope", thrown.Message);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

- [ ] **Step 10: Run it to verify it fails, confirm it passes once Steps 1-7 are in place (no new production code expected here), then update `docs/ARCHITECTURE.md`'s Rule bullet**

Add a clause: a Rule's own Background steps, though flattened into the scenario's step list at parse time, are still tracked (`PickleScenario.RuleBackgroundStepCount`) so Scenario Outline substitution can skip them, matching the existing Feature-level Background exclusion.

- [ ] **Step 11: Commit**

```bash
git add Editor/Parsing/PickleDocumentModel.cs Editor/Parsing/GherkinDocumentLoader.cs Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs docs/ARCHITECTURE.md
git commit -m "fix: exclude Rule-level Background steps from Scenario Outline placeholder substitution"
```

---

### Task 4: ADRs, board cards, and the ADR index

**Files:**
- Create: `docs/adr/0032-feature-less-files-are-valid-input.md` + `.meta`
- Create: `docs/adr/0033-preserve-and-bind-doc-string-media-type.md` + `.meta`
- Create: `docs/adr/0034-exclude-rule-level-background-from-outline-substitution.md` + `.meta`
- Modify: `docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md` (Status line only)
- Modify: `docs/adr/README.md` (add three rows; update 0019's Status cell)
- Move: `Pickle/boards/backlog/todo/handle-feature-less-feature-files-gracefully.md{,.meta}` -> `Pickle/boards/backlog/done/`
- Move: `Pickle/boards/backlog/todo/preserve-doc-string-media-type.md{,.meta}` -> `Pickle/boards/backlog/done/`
- Move: `Pickle/boards/backlog/todo/exclude-rule-level-background-steps-from-outline-placeholder-substitution.md{,.meta}` -> `Pickle/boards/backlog/done/`

**Interfaces:** None - this task only adds/moves documentation; nothing here is consumed by code.

- [ ] **Step 1: Write ADR 0032** ("Feature-less feature files are valid input, not a parse error")

Four-part format (Context/Decision/Consequences/References), following the style of `docs/adr/0007-isolate-bad-features-to-one-failing-test.md`. Context: the gap analysis finding and the empirical parser result (`Feature == null` for empty/whitespace/comments-only input). Decision: `GherkinDocumentLoader.Load` maps a null `Feature` to an empty `PickleFeature`, matching how a `Feature:` block with zero scenarios already behaves. Consequences: zero tests, no error, for input the Gherkin spec explicitly allows. References: this plan's spec doc, `Editor/Parsing/GherkinDocumentLoader.cs`, ADR 0007 (why this is *not* that case).

- [ ] **Step 2: Write ADR 0033** ("Preserve and bind a doc string's media type")

Context: `PickleStep.DocString` dropped the Gherkin AST's `ContentType`; a step had no way to know a payload's format without re-detecting it. Decision: add `DocStringMediaType` to `PickleStep` (additive, default `null`) and a new `PickleDocString` (`Content`, `MediaType`) type `ArgumentExtractor` binds as an alternative trailing parameter, alongside the untouched raw `string` binding. Consequences: existing step signatures are unaffected; a step that wants the media type opts in by declaring `PickleDocString` instead of `string`. References: this plan's spec doc, `Editor/Parsing/PickleDocumentModel.cs`, `Editor/Discovery/ArgumentExtractor.cs`, ADR 0018/0022 (the precedent for additive trailing-parameter binding).

- [ ] **Step 3: Write ADR 0034** ("Exclude Rule-level Background steps from Scenario Outline placeholder substitution")

Context: ADR 0019 excluded Feature-level Background from substitution but explicitly left Rule-level Background uncovered, because ADR 0006 flattens it into the scenario's own steps at parse time. Decision: add `PickleScenario.RuleBackgroundStepCount` (default `0`) and widen `ScenarioStepListBuilder.Build`'s skip count to `feature.Background.Count + scenario.RuleBackgroundStepCount` - same index-split shape ADR 0019 already used, not new Rule-aware branching. State: **Partially supersedes ADR 0019** (only its "Rule-level Background steps are not covered" consequence). Consequences: a Rule's own Background is now excluded at both layers, matching upstream Cucumber. References: this plan's spec doc, ADR 0006, ADR 0019, `Editor/Execution/ScenarioStepListBuilder.cs`.

- [ ] **Step 4: Amend ADR 0019's Status line**

Change:
```
**Status:** Accepted
```
to:
```
**Status:** Partially superseded by [0034](0034-exclude-rule-level-background-from-outline-substitution.md) (the Rule-level Background clause only; everything else is unchanged and still Accepted)
```
Do not touch any other line of ADR 0019 - its body is historical record.

- [ ] **Step 5: Update `docs/adr/README.md`**

Add three rows after `0031`, matching the existing table's column style exactly, and change `0019`'s Status cell from `Accepted` to `Partially superseded by [0034](0034-exclude-rule-level-background-from-outline-substitution.md)`.

- [ ] **Step 6: Create a `.meta` for each new ADR**

Copy the exact shape of an existing sibling, e.g. `docs/adr/0031-report-formats.md.meta`:
```
fileFormatVersion: 2
guid: <fresh random 32-char lowercase hex, unique in the repo>
TextScriptImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
```
Generate each GUID with a random source (e.g. `python3 -c "import uuid; print(uuid.uuid4().hex)"`) and confirm it doesn't collide with any existing `.meta`'s `guid:` value in the repo before using it.

- [ ] **Step 7: Move the three board cards from `todo/` to `done/`**

```bash
git mv Pickle/boards/backlog/todo/handle-feature-less-feature-files-gracefully.md Pickle/boards/backlog/done/
git mv Pickle/boards/backlog/todo/handle-feature-less-feature-files-gracefully.md.meta Pickle/boards/backlog/done/
git mv Pickle/boards/backlog/todo/preserve-doc-string-media-type.md Pickle/boards/backlog/done/
git mv Pickle/boards/backlog/todo/preserve-doc-string-media-type.md.meta Pickle/boards/backlog/done/
git mv Pickle/boards/backlog/todo/exclude-rule-level-background-steps-from-outline-placeholder-substitution.md Pickle/boards/backlog/done/
git mv Pickle/boards/backlog/todo/exclude-rule-level-background-steps-from-outline-placeholder-substitution.md.meta Pickle/boards/backlog/done/
```

`git mv` preserves each `.meta`'s existing GUID - do not regenerate these two.

- [ ] **Step 8: Run the full test suite one last time**

Run: the project's full Editor test run (Unity Test Runner / CI equivalent).
Expected: PASS, including every test added in Tasks 1-3.

- [ ] **Step 9: Commit**

```bash
git add docs/adr/0032-feature-less-files-are-valid-input.md docs/adr/0032-feature-less-files-are-valid-input.md.meta \
        docs/adr/0033-preserve-and-bind-doc-string-media-type.md docs/adr/0033-preserve-and-bind-doc-string-media-type.md.meta \
        docs/adr/0034-exclude-rule-level-background-from-outline-substitution.md docs/adr/0034-exclude-rule-level-background-from-outline-substitution.md.meta \
        docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md docs/adr/README.md \
        Pickle/boards/backlog/done/handle-feature-less-feature-files-gracefully.md Pickle/boards/backlog/done/handle-feature-less-feature-files-gracefully.md.meta \
        Pickle/boards/backlog/done/preserve-doc-string-media-type.md Pickle/boards/backlog/done/preserve-doc-string-media-type.md.meta \
        Pickle/boards/backlog/done/exclude-rule-level-background-steps-from-outline-placeholder-substitution.md Pickle/boards/backlog/done/exclude-rule-level-background-steps-from-outline-placeholder-substitution.md.meta
git commit -m "docs: record ADRs 0032-0034 and move the three group-6 cards to Done"
```
