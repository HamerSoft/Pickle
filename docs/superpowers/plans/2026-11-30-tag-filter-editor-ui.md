# Tag filter field in the Feature File Browser Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give the Feature File Browser window a text field that sets the existing `PickleTagFilter.Expression`, persists it project-locally via `EditorUserSettings`, and visibly marks (in the preview pane) which scenarios of the selected feature file the active filter would exclude.

**Architecture:** A small, UI-free `ScenarioFilterAnnotator` reuses the exact parsing/matching pipeline `GherkinSuiteAttribute` already uses (`GherkinDocumentLoader` → `ScenarioStepListBuilder` → `PickleTagFilter.Matches`) to compute, per preview line, whether it belongs to an excluded scenario block. `FeatureFileBrowserWindow` gets a new field + error label (wired through three new injectable delegates, matching the file's existing testability pattern) that validates input via `TagExpression.Parse` before ever touching the static `PickleTagFilter.Expression`, persists the raw text via `EditorUserSettings`, and re-renders the preview through the annotator on every change.

**Tech Stack:** C#, Unity UI Toolkit, NUnit (Unity Test Framework, EditMode).

**Spec:** `docs/superpowers/specs/2026-11-30-tag-filter-editor-ui-design.md`

## Global Constraints

- UI Toolkit only - no IMGUI anywhere in this feature.
- Do not change `PickleTagFilter`'s public surface or `GherkinSuiteAttribute`'s build-time exclusion behavior - `PickleTagFilterTests.cs` and the CI/CLI contract (ADR 0026) must keep passing unmodified.
- No Unity Test Runner window integration of any kind - everything lives in the Feature File Browser.
- Persistence key is the literal string `"Pickle.TagFilterExpression"`, via `UnityEditor.EditorUserSettings.SetConfigValue`/`GetConfigValue` - never `EditorPrefs`, never a committed asset.
- An empty/whitespace-only field value means "clear the filter" (`PickleTagFilter.Expression = null`), not a parse error - `TagExpression.Parse("")` throws and must never be called for an empty value.
- A persisted value is only ever applied to `PickleTagFilter.Expression` inside the Feature File Browser's own `CreateGUI` - no `[InitializeOnLoad]` or other background applier.
- Mixed-match Scenario Outline suffix text is exactly `"({excludedCount} of {totalCount} rows excluded by filter)"`.
- Multiple `Examples:` blocks under one outline get one combined total, placed on the first `Examples:` line only.
- A fully-excluded Scenario Outline is greyed including its `Examples:` header and data table, not just up to it.

## Review Focus

- Clearing the filter field after it held a valid expression must call `PickleTagFilter.Expression = null` (always-match), not silently leave the previous filter active - covered in Task 2.
- An untagged scenario (`Tags` empty) under an active filter must be excluded unless the filter itself matches no tags - covered in Task 1.
- Typing an invalid expression after a valid one was active, then correcting it, must clear the stale error label and actually re-apply the corrected filter - covered in Task 2.
- Selecting a feature file that fails to parse (`PickleParseException`) while a filter is active must not throw, and must fall back to today's unannotated preview rather than a half-built one - covered in Task 3.
- **Accepted limitation, not a task:** block-boundary detection in `ScenarioFilterAnnotator` is textual (`StartsWith` on each trimmed preview line), not based on real source positions from the parser - a doc-string body whose own content happens to start a line with literal text `"Scenario:"` or `"Examples:"` would be misread as a real boundary. Fixing this needs per-line position data `PickleDocumentModel` doesn't carry today; out of proportion to this card's `low` priority, in the same spirit as the design doc's other accepted simplifications (mixed-row suffixes, multi-block Examples).

---

## Task 1: `ScenarioFilterAnnotator`

**Files:**
- Create: `Editor/Tooling/FeatureBrowser/ScenarioFilterAnnotator.cs`
- Test: Create `Tests/Editor/Tooling/FeatureBrowser/ScenarioFilterAnnotatorTests.cs`

**Interfaces:**
- Produces: `internal readonly struct ScenarioLineAnnotation { internal bool Excluded { get; } internal string Suffix { get; } }` and `internal static class ScenarioFilterAnnotator { internal static IReadOnlyList<ScenarioLineAnnotation> Annotate(IReadOnlyList<string> lines, PickleFeature feature); }` - consumed by Task 3.

This task is pure logic: no `UnityEditor`/UI Toolkit dependency, so its tests build `PickleFeature`/`PickleScenario`/`PickleStep`/`PickleExamples` objects directly (all public constructors, `Editor/Parsing/PickleDocumentModel.cs`) rather than parsing real `.feature` text - Task 3 is where the real parser gets exercised end-to-end.

- [ ] **Step 1: Write the failing tests**

```csharp
// Tests/Editor/Tooling/FeatureBrowser/ScenarioFilterAnnotatorTests.cs
namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class ScenarioFilterAnnotatorTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void Annotate_NoScenarios_AllLinesNotExcluded()
        {
            PickleTagFilter.Expression = "@smoke";
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>());
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X" }, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.IsNull(result[0].Suffix);
        }

        [Test]
        public void Annotate_NoFilterSet_NothingExcluded()
        {
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), new[] { "@other" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X", "  Scenario: Y" }, feature);
            Assert.IsFalse(result[1].Excluded);
        }

        [Test]
        public void Annotate_ScenarioMatchesFilter_NotExcluded()
        {
            PickleTagFilter.Expression = "@smoke";
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), new[] { "@smoke" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X", "  Scenario: Y" }, feature);
            Assert.IsFalse(result[1].Excluded);
        }

        [Test]
        public void Annotate_ScenarioDoesNotMatchFilter_LineAndStepsExcluded_FeatureLineUnaffected()
        {
            PickleTagFilter.Expression = "@smoke";
            var step = new PickleStep("Given", "step", table: null, docString: null);
            var scenario = new PickleScenario("Y", new[] { step }, new[] { "@other" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Feature: X", "  Scenario: Y", "    Given step" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.IsTrue(result[1].Excluded);
            Assert.IsTrue(result[2].Excluded);
        }

        [Test]
        public void Annotate_UntaggedScenario_ExcludedWhenFilterRequiresATag()
        {
            PickleTagFilter.Expression = "@smoke";
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), Array.Empty<string>(), examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X", "  Scenario: Y" }, feature);
            Assert.IsTrue(result[1].Excluded);
        }

        [Test]
        public void Annotate_OutlineAllRowsExcluded_WholeBlockIncludingExamplesTableGreyed()
        {
            PickleTagFilter.Expression = "@keep";
            var step = new PickleStep("Given", "step <n>", table: null, docString: null);
            var examples = new PickleExamples(new[] { "n" },
                new IReadOnlyDictionary<string, string>[] { new Dictionary<string, string> { ["n"] = "1" } },
                new IReadOnlyList<string>[] { new[] { "@drop" } });
            var scenario = new PickleScenario("Z", new[] { step }, Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Scenario Outline: Z", "  Given step <n>", "  Examples:", "    | n |", "    | 1 |" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsTrue(result[0].Excluded);
            Assert.IsTrue(result[1].Excluded);
            Assert.IsTrue(result[2].Excluded, "Examples: line must be greyed when every row is excluded.");
            Assert.IsTrue(result[3].Excluded);
            Assert.IsTrue(result[4].Excluded);
        }

        [Test]
        public void Annotate_OutlineMixedRows_NotGreyed_SuffixOnExamplesLine()
        {
            PickleTagFilter.Expression = "@keep";
            var step = new PickleStep("Given", "step <n>", table: null, docString: null);
            var rows = new IReadOnlyDictionary<string, string>[]
            {
                new Dictionary<string, string> { ["n"] = "1" },
                new Dictionary<string, string> { ["n"] = "2" }
            };
            var rowTags = new IReadOnlyList<string>[] { new[] { "@keep" }, new[] { "@drop" } };
            var examples = new PickleExamples(new[] { "n" }, rows, rowTags);
            var scenario = new PickleScenario("Z", new[] { step }, Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Scenario Outline: Z", "  Given step <n>", "  Examples:", "    | n |", "    | 1 |", "    | 2 |" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.AreEqual("(1 of 2 rows excluded by filter)", result[2].Suffix);
        }

        [Test]
        public void Annotate_MultipleExamplesBlocks_CombinedTotalOnFirstExamplesLineOnly()
        {
            PickleTagFilter.Expression = "@keep";
            var step = new PickleStep("Given", "step <n>", table: null, docString: null);
            var rows = new IReadOnlyDictionary<string, string>[]
            {
                new Dictionary<string, string> { ["n"] = "1" },
                new Dictionary<string, string> { ["n"] = "2" }
            };
            var rowTags = new IReadOnlyList<string>[] { new[] { "@keep" }, new[] { "@drop" } };
            var examples = new PickleExamples(new[] { "n" }, rows, rowTags);
            var scenario = new PickleScenario("Z", new[] { step }, Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[]
            {
                "Scenario Outline: Z", "  Given step <n>",
                "  Examples:", "    | n |", "    | 1 |",
                "  Examples:", "    | n |", "    | 2 |"
            };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.AreEqual("(1 of 2 rows excluded by filter)", result[2].Suffix);
            Assert.IsNull(result[5].Suffix, "Second Examples: line must not repeat the suffix.");
        }

        [Test]
        public void Annotate_MultipleScenarios_EachExcludedIndependently()
        {
            PickleTagFilter.Expression = "@keep";
            var kept = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@keep" }, examples: null);
            var dropped = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { kept, dropped });
            var lines = new[] { "Scenario: A", "Scenario: B" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.IsTrue(result[1].Excluded);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run the package's Editor test suite (Unity Test Runner, EditMode) filtered to `ScenarioFilterAnnotatorTests`.
Expected: FAIL/compile error - `ScenarioFilterAnnotator` and `ScenarioLineAnnotation` don't exist yet.

- [ ] **Step 3: Implement `ScenarioFilterAnnotator` in `Editor/Tooling/FeatureBrowser/ScenarioFilterAnnotator.cs`**

```csharp
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    internal readonly struct ScenarioLineAnnotation
    {
        internal bool Excluded { get; }
        internal string Suffix { get; }
        internal ScenarioLineAnnotation(bool excluded, string suffix = null) { Excluded = excluded; Suffix = suffix; }
    }

    internal static class ScenarioFilterAnnotator
    {
        internal static IReadOnlyList<ScenarioLineAnnotation> Annotate(IReadOnlyList<string> lines, PickleFeature feature)
        {
            // implement the algorithm below
        }
    }
}
```

Algorithm (the signature/tests above don't fully determine this correlation logic, so it's spelled out):

```
scenarioIndex = -1; currentExcluded = false; pendingSuffix = null; suffixPlaced = false
for i in 0..lines.Count-1:
    trimmed = lines[i].TrimStart()
    if trimmed starts with "Scenario Outline:" or (not already matched) "Scenario:":
        scenarioIndex++
        scenario = feature.Scenarios[scenarioIndex]
        cases = ScenarioStepListBuilder.Build(feature, scenario)
        matchFlags = [PickleTagFilter.Matches(c.Tags) for c in cases]
        currentExcluded = matchFlags.Count > 0 && matchFlags.All(m => !m)
        excludedCount = matchFlags.Count(m => !m)
        pendingSuffix = (!currentExcluded && scenario.Examples != null && excludedCount > 0)
            ? $"({excludedCount} of {matchFlags.Count} rows excluded by filter)"
            : null
        suffixPlaced = false
    suffixForThisLine = null
    if pendingSuffix != null && !suffixPlaced && trimmed starts with "Examples:":
        suffixForThisLine = pendingSuffix
        suffixPlaced = true
    annotations[i] = new ScenarioLineAnnotation(currentExcluded, suffixForThisLine)
return annotations
```

Check `"Scenario Outline:"` before `"Scenario:"` (same ordering `GherkinLineRenderer` already uses) even though the two prefixes don't actually collide here - keeps the two keyword checks visibly consistent with that file's existing convention.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filtered EditMode suite.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/ScenarioFilterAnnotator.cs Tests/Editor/Tooling/FeatureBrowser/ScenarioFilterAnnotatorTests.cs
git commit -m "feat: add ScenarioFilterAnnotator for tag-filter preview marking"
```

---

## Task 2: Tag filter field, validation, and persistence

**Files:**
- Modify: `Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs`
- Modify: `Tests/Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindowTests.cs`

**Interfaces:**
- Consumes: `TagExpression.Parse(string)` (`Editor/Execution/TagExpression.cs`, `internal`, throws `PickleTagExpressionException`), `PickleTagFilter.Expression` setter (`Editor/Execution/PickleTagFilter.cs`).
- Produces: `internal const string TagFilterSettingsKey = "Pickle.TagFilterExpression"`, `internal Func<string> ReadPersistedExpression`, `internal Action<string> PersistExpression`, `internal Action<string> SetFilterExpression`, `internal TextField TagFilterField { get; }`, `internal Label TagFilterErrorLabel { get; }`, `internal void ApplyTagFilterExpression(string rawValue)` - Task 3 calls `OnFeatureFileSelected` (already public-internal) after filter changes; nothing else from this task is consumed elsewhere.

- [ ] **Step 1: Write the failing tests**

Add a `[TearDown]` reset alongside the existing one (a shared static the whole file now touches):

```csharp
[TearDown]
public void TearDown()
{
    PickleTagFilter.Expression = null;
    foreach (var window in _windows) { if (window != null) UnityEngine.Object.DestroyImmediate(window); }
    _windows.Clear();
}
```

```csharp
[Test]
public void CreateGUI_BuildsTagFilterFieldAboveSplitView()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => null;
    window.CreateGUI();

    Assert.IsNotNull(window.TagFilterField);
    Assert.IsNotNull(window.TagFilterErrorLabel);
    var children = window.rootVisualElement.Children().ToList();
    var filterRowIndex = children.FindIndex(c => c.Contains(window.TagFilterField));
    var splitViewIndex = children.FindIndex(c => c == window.SplitView);
    Assert.Less(filterRowIndex, splitViewIndex, "Tag filter row must render above the split view.");
}

[Test]
public void ApplyTagFilterExpression_ValidExpression_SetsFilterAndPersists_ClearsError()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => null;
    string captured = "UNSET", persisted = null;
    window.SetFilterExpression = v => captured = v;
    window.PersistExpression = v => persisted = v;
    window.CreateGUI();

    window.ApplyTagFilterExpression("@smoke and not @slow");

    Assert.AreEqual("@smoke and not @slow", captured);
    Assert.AreEqual("@smoke and not @slow", persisted);
    Assert.AreEqual(DisplayStyle.None, window.TagFilterErrorLabel.style.display.value);
}

[Test]
public void ApplyTagFilterExpression_InvalidExpression_ShowsError_DoesNotSetFilter_StillPersistsRawText()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => null;
    string captured = "UNSET", persisted = null;
    window.SetFilterExpression = v => captured = v;
    window.PersistExpression = v => persisted = v;
    window.CreateGUI();

    window.ApplyTagFilterExpression("@smoke and");

    Assert.AreEqual("UNSET", captured, "An invalid expression must never reach PickleTagFilter.Expression.");
    Assert.AreEqual("@smoke and", persisted);
    Assert.AreNotEqual(DisplayStyle.None, window.TagFilterErrorLabel.style.display.value);
    Assert.IsTrue(window.TagFilterErrorLabel.text.Length > 0);
}

[Test]
public void ApplyTagFilterExpression_EmptyValue_ClearsFilterToNull_NoError()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => null;
    string captured = "UNSET";
    window.SetFilterExpression = v => captured = v;
    window.PersistExpression = v => { };
    window.CreateGUI();
    window.ApplyTagFilterExpression("@smoke");

    window.ApplyTagFilterExpression("   ");

    Assert.IsNull(captured);
    Assert.AreEqual(DisplayStyle.None, window.TagFilterErrorLabel.style.display.value);
}

[Test]
public void ApplyTagFilterExpression_RecoversFromInvalidToValid_ClearsStaleError_AppliesNewFilter()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => null;
    string captured = "UNSET";
    window.SetFilterExpression = v => captured = v;
    window.PersistExpression = v => { };
    window.CreateGUI();
    window.ApplyTagFilterExpression("@smoke and");
    Assert.AreNotEqual(DisplayStyle.None, window.TagFilterErrorLabel.style.display.value);

    window.ApplyTagFilterExpression("@smoke and not @slow");

    Assert.AreEqual("@smoke and not @slow", captured);
    Assert.AreEqual(DisplayStyle.None, window.TagFilterErrorLabel.style.display.value);
}

[Test]
public void CreateGUI_PersistedValueNonEmpty_AppliesItAndPopulatesField()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => "@smoke";
    string captured = "UNSET";
    window.SetFilterExpression = v => captured = v;
    window.PersistExpression = v => { };

    window.CreateGUI();

    Assert.AreEqual("@smoke", window.TagFilterField.value);
    Assert.AreEqual("@smoke", captured);
}

[Test]
public void CreateGUI_PersistedValueEmptyOrAbsent_NeverTouchesPickleTagFilterExpression()
{
    var window = CreateWindow();
    window.DiscoverFeatureFiles = () => Array.Empty<string>();
    window.ReadPersistedExpression = () => null;
    string captured = "UNSET";
    window.SetFilterExpression = v => captured = v;

    window.CreateGUI();

    Assert.AreEqual("UNSET", captured);
    Assert.AreEqual(string.Empty, window.TagFilterField.value);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run the EditMode suite filtered to `FeatureFileBrowserWindowTests`.
Expected: FAIL/compile error - `TagFilterField`, `ReadPersistedExpression`, `SetFilterExpression`, `PersistExpression`, `ApplyTagFilterExpression` don't exist yet.

- [ ] **Step 3: Implement the field, delegates, and `ApplyTagFilterExpression` in `FeatureFileBrowserWindow.cs`**

Add near the top of the class, alongside the existing injectable delegates (`DiscoverFeatureFiles` etc.):

```csharp
internal const string TagFilterSettingsKey = "Pickle.TagFilterExpression";

internal Func<string> ReadPersistedExpression = () => EditorUserSettings.GetConfigValue(TagFilterSettingsKey);
internal Action<string> PersistExpression = value => EditorUserSettings.SetConfigValue(TagFilterSettingsKey, value);
internal Action<string> SetFilterExpression = value => PickleTagFilter.Expression = value;

internal TextField TagFilterField { get; private set; }
internal Label TagFilterErrorLabel { get; private set; }
```

`OnFeatureFileSelected` (called from `ApplyTagFilterExpression`'s re-render step) dereferences `PreviewScrollView`/`EditButton`/`RevealButton`/`NvimButton` unconditionally before its own null/selection checks - calling it before those exist crashes with a `NullReferenceException`. So this splits into two edits to `CreateGUI`: build+place the field early (pure construction, nothing dereferences it yet), but only *apply* the persisted value once every other element in the method already exists.

Near the top of `CreateGUI` (construction + visual placement only - safe to run before anything else exists):

```csharp
TagFilterField = new TextField("Tag filter:")
{
    tooltip = "Changes take effect next time the Test Runner refreshes its test list."
};
TagFilterErrorLabel = new Label { style = { display = DisplayStyle.None } };
TagFilterField.RegisterValueChangedCallback(evt => ApplyTagFilterExpression(evt.newValue));
var filterRow = new VisualElement();
filterRow.Add(TagFilterField);
filterRow.Add(TagFilterErrorLabel);
// Insert, not Add: this must render above splitView regardless of when in this
// method splitView itself gets added to rootVisualElement.
rootVisualElement.Insert(0, filterRow);

var persistedExpression = ReadPersistedExpression();
TagFilterField.SetValueWithoutNotify(persistedExpression ?? string.Empty);
```

At the very end of `CreateGUI`, after the existing `NvimButton.SetEnabled(false);` line (everything else now exists, so `OnFeatureFileSelected` is safe to reach):

```csharp
if (!string.IsNullOrWhiteSpace(persistedExpression))
{
    ApplyTagFilterExpression(persistedExpression);
}
```

Implement:

```csharp
internal void ApplyTagFilterExpression(string rawValue)
{
    PersistExpression(rawValue);

    if (string.IsNullOrWhiteSpace(rawValue))
    {
        SetFilterExpression(null);
        TagFilterErrorLabel.style.display = DisplayStyle.None;
    }
    else
    {
        try
        {
            TagExpression.Parse(rawValue);
            SetFilterExpression(rawValue);
            TagFilterErrorLabel.style.display = DisplayStyle.None;
        }
        catch (PickleTagExpressionException e)
        {
            TagFilterErrorLabel.text = e.Message;
            TagFilterErrorLabel.style.display = DisplayStyle.Flex;
        }
    }

    OnFeatureFileSelected(SelectedNode);
}
```

`TagExpression`/`PickleTagExpressionException` need `using HamerSoft.Pickle.Editor.Execution;` (already present or add it); `EditorUserSettings` needs `using UnityEditor;` (likely already present via other `UnityEditor` usings in this file - add if not).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filtered suite.
Expected: PASS.

- [ ] **Step 5: Manually verify the live field wiring in the real Editor**

The `RegisterValueChangedCallback` wiring itself (as opposed to `ApplyTagFilterExpression`'s own logic, fully covered above) is not unit-tested: this file's `rootVisualElement` has no attached panel in EditMode NUnit tests, the same reason this file's existing tests simulate button clicks via reflection on `Clickable.Invoke` rather than real pointer dispatch, and `TextField.value`'s setter dispatches its `ChangeEvent` only when attached to a panel. Confirm by opening the real window (`Tools > HamerSoft > Pickle > Feature File Browser`), typing an expression, and observing the preview react (Task 3) and the setting surviving a window close/reopen.

- [ ] **Step 6: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs Tests/Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindowTests.cs
git commit -m "feat: add tag filter field with EditorUserSettings persistence to Feature File Browser"
```

---

## Task 3: Preview marking of excluded scenarios

**Files:**
- Modify: `Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs` (`OnFeatureFileSelected`)
- Modify: `Tests/Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindowTests.cs`

**Interfaces:**
- Consumes: `ScenarioFilterAnnotator.Annotate(IReadOnlyList<string>, PickleFeature)` (Task 1), `GherkinDocumentLoader.Load(string)` (`Editor/Parsing/GherkinDocumentLoader.cs`, throws `PickleParseException`), `PickleTagFilter.Expression` (read-only here).
- Produces: nothing new consumed elsewhere - this is the final integration point.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void OnFeatureFileSelected_ScenarioExcludedByFilter_ScenarioAndStepLinesDimmed_FeatureLineNot()
{
    PickleTagFilter.Expression = "@smoke";
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n    Given step\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => Array.Empty<string>();
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

        Assert.AreEqual(1f, ((Label)window.PreviewScrollView[0]).style.opacity.value);
        Assert.AreEqual(0.5f, ((Label)window.PreviewScrollView[1]).style.opacity.value);
        Assert.AreEqual(0.5f, ((Label)window.PreviewScrollView[2]).style.opacity.value);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void OnFeatureFileSelected_ScenarioMatchesFilter_NotDimmed()
{
    PickleTagFilter.Expression = "@smoke";
    var tempPath = WriteTempFeature("Feature: X\n  @smoke\n  Scenario: Y\n    Given step\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => Array.Empty<string>();
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

        Assert.AreEqual(1f, ((Label)window.PreviewScrollView[2]).style.opacity.value);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void OnFeatureFileSelected_NoFilterSet_NeverDims_EvenForUnmatchedTags()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n    Given step\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => Array.Empty<string>();
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

        for (var i = 0; i < window.PreviewScrollView.childCount; i++)
            Assert.AreEqual(1f, ((Label)window.PreviewScrollView[i]).style.opacity.value);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void OnFeatureFileSelected_MalformedFeatureFile_FilterSet_DoesNotThrow_RendersUnannotated()
{
    PickleTagFilter.Expression = "@smoke";
    var tempPath = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => Array.Empty<string>();
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        Assert.DoesNotThrow(() => window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath)));
        for (var i = 0; i < window.PreviewScrollView.childCount; i++)
            Assert.AreEqual(1f, ((Label)window.PreviewScrollView[i]).style.opacity.value);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void OnFeatureFileSelected_MixedOutline_ExamplesLineGetsSuffix()
{
    PickleTagFilter.Expression = "@keep";
    var tempPath = WriteTempFeature(
        "Feature: X\n" +
        "  Scenario Outline: Z\n" +
        "    Given step <n>\n\n" +
        "    @keep\n" +
        "    Examples:\n" +
        "      | n |\n" +
        "      | 1 |\n\n" +
        "    @drop\n" +
        "    Examples:\n" +
        "      | n |\n" +
        "      | 2 |\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => Array.Empty<string>();
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

        var examplesLabel = window.PreviewScrollView.Children()
            .Cast<Label>().First(l => l.text.Contains("Examples:"));
        StringAssert.Contains("1 of 2 rows excluded by filter", examplesLabel.text);
    }
    finally { File.Delete(tempPath); }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run the EditMode suite filtered to `FeatureFileBrowserWindowTests`.
Expected: FAIL - labels aren't dimmed/suffixed yet (opacity always 1, no suffix text).

- [ ] **Step 3: Rewrite the preview-rendering loop in `OnFeatureFileSelected`**

Replace the existing `foreach (var line in lines) { PreviewScrollView.Add(...); }` with:

```csharp
IReadOnlyList<ScenarioLineAnnotation> annotations = null;
if (!string.IsNullOrEmpty(PickleTagFilter.Expression))
{
    try
    {
        var feature = GherkinDocumentLoader.Load(absolutePath);
        annotations = ScenarioFilterAnnotator.Annotate(lines, feature);
    }
    catch (PickleParseException)
    {
        annotations = null;
    }
}

for (var i = 0; i < lines.Length; i++)
{
    var label = new Label(GherkinLineRenderer.ToRichText(lines[i])) { enableRichText = true };
    var annotation = annotations != null && i < annotations.Count ? annotations[i] : default;
    if (annotation.Excluded)
    {
        label.style.opacity = 0.5f;
    }
    if (annotation.Suffix != null)
    {
        label.text += $" <color=#808080>{annotation.Suffix}</color>";
    }
    PreviewScrollView.Add(label);
}
```

`GherkinDocumentLoader`/`PickleParseException` need `using HamerSoft.Pickle.Editor.Parsing;` (likely already present for other reasons - add if not). The `string.IsNullOrEmpty(PickleTagFilter.Expression)` guard keeps today's behavior byte-for-byte unchanged whenever no filter is active - no parsing, no risk of a newly-introduced `PickleParseException` path, for every existing test in this file that never sets a filter.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filtered suite, and the full `FeatureFileBrowserWindowTests` class (to confirm no regression in the pre-existing tests that don't set a filter).
Expected: PASS, all of them.

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs Tests/Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindowTests.cs
git commit -m "feat: mark tag-filter-excluded scenarios in the Feature File Browser preview"
```

---

## Self-Review

**Spec coverage:** Goal 1 (field sets `Expression`) → Task 2. Goal 2 (persists via `EditorUserSettings`) → Task 2. Goal 3 (preview marks exclusions) → Task 3. Goal 4 (inline error, not a console exception) → Task 2. All "Decisions made" points are either structural (field location, persistence mechanism - reflected in Task 2's file/API choices) or already load-bearing in the tasks above. All ten "What's left to the builder" items map onto a task: 1→Task 2 Step 3, 2/3→Task 2, 4→Task 2 (`TagFilterSettingsKey`), 5→Task 2 (delegate seams), 6/7→Task 1+3, 8→Task 2 (`Label`, no `HelpBox`), 9→Task 2 Step 3 tooltip, 10→all tasks (same file).

**Step scan:** every test step names its exact assertions and values; every code step gives the exact signature plus, where the body isn't determined by the signature/tests alone (the `Annotate` correlation walk), a written algorithm rather than a vague instruction.

**Type consistency:** `ScenarioLineAnnotation`/`ScenarioFilterAnnotator.Annotate` (Task 1) match the type Task 3 consumes exactly. `ApplyTagFilterExpression`, `TagFilterField`, `TagFilterErrorLabel`, `ReadPersistedExpression`, `PersistExpression`, `SetFilterExpression` are named identically everywhere they're referenced across Tasks 2 and 3.

**Review Focus:** all four testable items have a named test in the task that owns them (listed above); the fifth (textual boundary detection) is recorded as an accepted limitation rather than a task, since fixing it is out of proportion to this card's priority.

**Proportion:** three tasks, each with a handful of named tests and one short implementation step; no task's code block is longer than the behavior it's pinning down.
