# Tree-level fully-excluded indicator Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Dim a file node in the Feature File Browser tree when every scenario in it is excluded by the active tag filter, and dim a folder node when every file beneath it is dimmed.

**Architecture:** A new pure checker (`FeatureExclusionChecker`) decides "is this whole feature excluded?" from an already-parsed `PickleFeature`. A new parse-once cache (`FeatureParseCache`) parses every discovered feature file exactly once per tree (re)build. A new tree-walking pass (`FeatureFileTree.ApplyExclusionFlags`) sets a `FullyExcluded` flag on every node, bottom-up, from that cache. `FeatureFileBrowserWindow` wires the cache + flag pass into `CreateGUI`/`RefreshTree` (full reparse) and into `ApplyTagFilterExpression` (flags only, reusing the existing cache - no reparse per keystroke), and `bindItem` renders `FullyExcluded` as the same `opacity` dimming the preview pane already uses.

**Tech Stack:** C#, Unity Editor (UI Toolkit), NUnit (Unity Test Framework, Edit Mode tests).

**Spec:** `docs/superpowers/specs/2026-12-01-tree-exclusion-indicator-design.md`

## Global Constraints

- Reuses `PickleTagFilter.Matches` as the single source of truth for exclusion - never a second tag-matching implementation.
- A file that fails to parse (`PickleParseException`) is treated as "unknown", i.e. not fully excluded (shown normal) - never crashes the tree.
- Dim-only visual treatment: no count/badge, no new icon asset, no IMGUI.
- A dimmed node stays fully selectable/clickable - opacity only, never `SetEnabled(false)`.
- Changing the tag filter text must never re-parse feature files from disk - it must reuse the already-cached parsed `PickleFeature`s.
- An empty folder (zero children) is never vacuously "fully excluded".

## Review Focus

- A Scenario Outline with zero Examples rows (`ScenarioStepListBuilder.Build` returns zero cases for that scenario) must not crash and must not count as "excluded" - a scenario with no runnable cases is not meaningfully excluded by a filter.
- A `.feature` file that fails to parse must not dim (it's "unknown", not "excluded") and must not throw out of the tree-building path.
- An empty folder (no children) must read as not-fully-excluded, not vacuously true.
- Clearing the tag filter (empty string) must immediately un-dim every previously-dimmed node, not just the selected file's preview.
- Editing the tag filter text must not call `ResolveAbsolutePath`/re-parse any file - only the cheap flag recompute may run.

---

### Task 1: FeatureExclusionChecker

**Files:**
- Create: `Editor/Tooling/FeatureBrowser/FeatureExclusionChecker.cs`
- Test: `Tests/Editor/Tooling/FeatureBrowser/FeatureExclusionCheckerTests.cs`

**Interfaces:**
- Produces: `internal static class FeatureExclusionChecker { internal static bool IsFullyExcluded(PickleFeature feature); }`
- Consumes: `HamerSoft.Pickle.Editor.Execution.ScenarioStepListBuilder.Build(PickleFeature, PickleScenario)`, `HamerSoft.Pickle.Editor.Execution.PickleTagFilter.Matches(IReadOnlyList<string>)` (both already exist).

- [ ] **Step 1: Write the failing tests**

```csharp
using System;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureExclusionCheckerTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void IsFullyExcluded_NoScenarios_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@smoke";
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>());
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_NoFilterSet_ReturnsFalse_EvenWithUnmatchedTags()
        {
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), new[] { "@other" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_AllScenariosExcluded_ReturnsTrue()
        {
            PickleTagFilter.Expression = "@keep";
            var a = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var b = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { a, b });
            Assert.IsTrue(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OneScenarioMatches_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@keep";
            var kept = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@keep" }, examples: null);
            var dropped = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { kept, dropped });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OutlineAllRowsExcluded_CountsScenarioAsExcluded_ReturnsTrue()
        {
            PickleTagFilter.Expression = "@keep";
            var examples = new PickleExamples(new[] { "n" },
                new System.Collections.Generic.IReadOnlyDictionary<string, string>[]
                    { new System.Collections.Generic.Dictionary<string, string> { ["n"] = "1" } },
                new System.Collections.Generic.IReadOnlyList<string>[] { new[] { "@drop" } });
            var scenario = new PickleScenario("Z", Array.Empty<PickleStep>(), Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsTrue(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OutlineMixedRows_ScenarioNotExcluded_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@keep";
            var rows = new System.Collections.Generic.IReadOnlyDictionary<string, string>[]
            {
                new System.Collections.Generic.Dictionary<string, string> { ["n"] = "1" },
                new System.Collections.Generic.Dictionary<string, string> { ["n"] = "2" }
            };
            var rowTags = new System.Collections.Generic.IReadOnlyList<string>[] { new[] { "@keep" }, new[] { "@drop" } };
            var examples = new PickleExamples(new[] { "n" }, rows, rowTags);
            var scenario = new PickleScenario("Z", Array.Empty<PickleStep>(), Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OutlineWithNoRows_ScenarioNotExcluded_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@keep";
            var examples = new PickleExamples(new[] { "n" },
                Array.Empty<System.Collections.Generic.IReadOnlyDictionary<string, string>>());
            var scenario = new PickleScenario("Z", Array.Empty<PickleStep>(), Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureExclusionCheckerTests`
Expected: FAIL (compile error - `FeatureExclusionChecker` does not exist yet).

- [ ] **Step 3: Implement `FeatureExclusionChecker.IsFullyExcluded(PickleFeature feature)` in `Editor/Tooling/FeatureBrowser/FeatureExclusionChecker.cs`**

A feature is fully excluded iff it has at least one scenario, and every scenario is itself fully excluded. A scenario is fully excluded iff `ScenarioStepListBuilder.Build(feature, scenario)` returns at least one case, and none of those cases' `Tags` satisfy `PickleTagFilter.Matches`. This mirrors `ScenarioFilterAnnotator`'s existing per-scenario `currentExcluded` computation, lifted to feature level, without needing raw preview lines.

- [ ] **Step 4: Run tests to verify they pass**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureExclusionCheckerTests`
Expected: PASS (all 7 tests).

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/FeatureExclusionChecker.cs Tests/Editor/Tooling/FeatureBrowser/FeatureExclusionCheckerTests.cs
git commit -m "feat: add FeatureExclusionChecker for whole-feature exclusion"
```

---

### Task 2: FeatureParseCache

**Files:**
- Create: `Editor/Tooling/FeatureBrowser/FeatureParseCache.cs`
- Test: `Tests/Editor/Tooling/FeatureBrowser/FeatureParseCacheTests.cs`

**Interfaces:**
- Produces: `internal static class FeatureParseCache { internal static IReadOnlyDictionary<string, PickleFeature> Build(IReadOnlyList<string> assetPaths, Func<string, string> resolveAbsolutePath); }`
- Consumes: `HamerSoft.Pickle.Editor.Parsing.GherkinDocumentLoader.Load(string)`, `HamerSoft.Pickle.Editor.Parsing.PickleParseException` (both already exist).

- [ ] **Step 1: Write the failing tests**

```csharp
using System;
using System.IO;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureParseCacheTests
    {
        [Test]
        public void Build_EmptyInput_ReturnsEmptyDictionary()
        {
            var result = FeatureParseCache.Build(Array.Empty<string>(), p => p);
            Assert.AreEqual(0, result.Count);
        }

        [Test]
        public void Build_ValidFile_IncludesParsedFeatureKeyedByAssetPath()
        {
            var path = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var result = FeatureParseCache.Build(new[] { path }, p => p);
                Assert.IsTrue(result.ContainsKey(path));
                Assert.AreEqual("X", result[path].Name);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void Build_MalformedFile_OmitsItFromCache_DoesNotThrow()
        {
            var path = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
            try
            {
                IReadOnlyDictionary<string, HamerSoft.Pickle.Editor.Parsing.PickleFeature> result = null;
                Assert.DoesNotThrow(() => result = FeatureParseCache.Build(new[] { path }, p => p));
                Assert.IsFalse(result.ContainsKey(path));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void Build_MixOfValidAndInvalid_OnlyValidIncluded()
        {
            var good = WriteTempFeature("Feature: Good\n  Scenario: Y\n");
            var bad = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
            try
            {
                var result = FeatureParseCache.Build(new[] { good, bad }, p => p);
                Assert.IsTrue(result.ContainsKey(good));
                Assert.IsFalse(result.ContainsKey(bad));
            }
            finally { File.Delete(good); File.Delete(bad); }
        }

        private static string WriteTempFeature(string contents)
        {
            var path = Path.Combine(Path.GetTempPath(), $"pickle_parsecache_test_{Guid.NewGuid():N}.feature");
            File.WriteAllText(path, contents);
            return path;
        }
    }
}
```

Add `using System.Collections.Generic;` and `using HamerSoft.Pickle.Editor.Parsing;` to the usings as needed for `IReadOnlyDictionary`/`PickleFeature` to resolve.

- [ ] **Step 2: Run tests to verify they fail**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureParseCacheTests`
Expected: FAIL (compile error - `FeatureParseCache` does not exist yet).

- [ ] **Step 3: Implement `FeatureParseCache.Build(IReadOnlyList<string> assetPaths, Func<string, string> resolveAbsolutePath)` in `Editor/Tooling/FeatureBrowser/FeatureParseCache.cs`**

For each asset path, resolve it to an absolute path and call `GherkinDocumentLoader.Load`. On success, add `assetPath -> PickleFeature` to the result dictionary (`StringComparer.Ordinal` keys, matching `FeatureFileTree`'s own path-keying convention). On `PickleParseException`, skip that path entirely (it is omitted, not stored as null) - callers treat a missing key as "unknown".

- [ ] **Step 4: Run tests to verify they pass**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureParseCacheTests`
Expected: PASS (all 4 tests).

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/FeatureParseCache.cs Tests/Editor/Tooling/FeatureBrowser/FeatureParseCacheTests.cs
git commit -m "feat: add FeatureParseCache for parse-once feature caching"
```

---

### Task 3: Tree exclusion-flag rollup

**Files:**
- Modify: `Editor/Tooling/FeatureBrowser/FeatureFileTree.cs`
- Test: `Tests/Editor/Tooling/FeatureBrowser/FeatureFileTreeTests.cs`

**Interfaces:**
- Consumes: Task 1's `FeatureExclusionChecker.IsFullyExcluded(PickleFeature)`.
- Produces: `FeatureFileTreeNode.FullyExcluded { get; set; }` (new mutable property, default `false`); `internal static void FeatureFileTree.ApplyExclusionFlags(IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> roots, IReadOnlyDictionary<string, PickleFeature> parsedFeatures)`.

- [ ] **Step 1: Write the failing tests**

Add to `FeatureFileTreeTests.cs` (add `using HamerSoft.Pickle.Editor.Execution;`, `using HamerSoft.Pickle.Editor.Parsing;`, and a `[TearDown]` resetting `PickleTagFilter.Expression = null`, matching `ScenarioFilterAnnotatorTests`'s pattern):

```csharp
[TearDown]
public void TearDown() => PickleTagFilter.Expression = null;

private static PickleFeature ExcludedFeature()
{
    var scenario = new PickleScenario("S", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
    return new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
}

private static PickleFeature IncludedFeature()
{
    var scenario = new PickleScenario("S", Array.Empty<PickleStep>(), new[] { "@keep" }, examples: null);
    return new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
}

[Test]
public void ApplyExclusionFlags_FileInCache_FullyExcluded_SetsTrue()
{
    PickleTagFilter.Expression = "@keep";
    var roots = FeatureFileTree.Build(new[] { "Assets/A.feature" });
    var cache = new Dictionary<string, PickleFeature> { ["Assets/A.feature"] = ExcludedFeature() };

    FeatureFileTree.ApplyExclusionFlags(roots, cache);

    Assert.IsTrue(roots[0].data.FullyExcluded);
}

[Test]
public void ApplyExclusionFlags_FileInCache_NotFullyExcluded_SetsFalse()
{
    PickleTagFilter.Expression = "@keep";
    var roots = FeatureFileTree.Build(new[] { "Assets/A.feature" });
    var cache = new Dictionary<string, PickleFeature> { ["Assets/A.feature"] = IncludedFeature() };

    FeatureFileTree.ApplyExclusionFlags(roots, cache);

    Assert.IsFalse(roots[0].data.FullyExcluded);
}

[Test]
public void ApplyExclusionFlags_FileNotInCache_SetsFalse()
{
    PickleTagFilter.Expression = "@keep";
    var roots = FeatureFileTree.Build(new[] { "Assets/A.feature" });
    var cache = new Dictionary<string, PickleFeature>();

    FeatureFileTree.ApplyExclusionFlags(roots, cache);

    Assert.IsFalse(roots[0].data.FullyExcluded);
}

[Test]
public void ApplyExclusionFlags_FolderAllChildrenExcluded_SetsTrueOnFolder()
{
    PickleTagFilter.Expression = "@keep";
    var roots = FeatureFileTree.Build(new[] { "Assets/A/One.feature", "Assets/A/Two.feature" });
    var cache = new Dictionary<string, PickleFeature>
    {
        ["Assets/A/One.feature"] = ExcludedFeature(),
        ["Assets/A/Two.feature"] = ExcludedFeature(),
    };

    FeatureFileTree.ApplyExclusionFlags(roots, cache);

    var folder = roots[0].children.First(c => c.data.Name == "A");
    Assert.IsTrue(folder.data.FullyExcluded);
}

[Test]
public void ApplyExclusionFlags_FolderSomeChildrenNotExcluded_SetsFalseOnFolder()
{
    PickleTagFilter.Expression = "@keep";
    var roots = FeatureFileTree.Build(new[] { "Assets/A/One.feature", "Assets/A/Two.feature" });
    var cache = new Dictionary<string, PickleFeature>
    {
        ["Assets/A/One.feature"] = ExcludedFeature(),
        ["Assets/A/Two.feature"] = IncludedFeature(),
    };

    FeatureFileTree.ApplyExclusionFlags(roots, cache);

    var folder = roots[0].children.First(c => c.data.Name == "A");
    Assert.IsFalse(folder.data.FullyExcluded);
}

[Test]
public void ApplyExclusionFlags_NestedFolders_RollsUpTransitively()
{
    PickleTagFilter.Expression = "@keep";
    var roots = FeatureFileTree.Build(new[] { "Assets/A/B/One.feature" });
    var cache = new Dictionary<string, PickleFeature> { ["Assets/A/B/One.feature"] = ExcludedFeature() };

    FeatureFileTree.ApplyExclusionFlags(roots, cache);

    var folderA = roots[0].children.First(c => c.data.Name == "A");
    var folderB = folderA.children.First(c => c.data.Name == "B");
    Assert.IsTrue(folderB.data.FullyExcluded);
    Assert.IsTrue(folderA.data.FullyExcluded);
}

[Test]
public void ApplyExclusionFlags_EmptyRoots_DoesNotThrow()
{
    Assert.DoesNotThrow(() => FeatureFileTree.ApplyExclusionFlags(
        Array.Empty<TreeViewItemData<FeatureFileTreeNode>>(), new Dictionary<string, PickleFeature>()));
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureFileTreeTests`
Expected: FAIL (compile error - `FeatureFileTreeNode.FullyExcluded` and `FeatureFileTree.ApplyExclusionFlags` do not exist yet).

- [ ] **Step 3: Implement in `Editor/Tooling/FeatureBrowser/FeatureFileTree.cs`**

Add `internal bool FullyExcluded { get; set; }` to `FeatureFileTreeNode` (default `false`, settable since this is recomputed in place rather than rebuilt). Add:

```csharp
internal static void ApplyExclusionFlags(IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> roots,
    IReadOnlyDictionary<string, PickleFeature> parsedFeatures)
{
    foreach (var root in roots)
    {
        Apply(root, parsedFeatures);
    }
}

private static bool Apply(TreeViewItemData<FeatureFileTreeNode> item,
    IReadOnlyDictionary<string, PickleFeature> parsedFeatures)
{
    bool excluded;
    if (item.data.IsFile)
    {
        excluded = parsedFeatures.TryGetValue(item.data.AssetPath, out var feature) &&
                   FeatureExclusionChecker.IsFullyExcluded(feature);
    }
    else
    {
        var children = item.children?.ToList() ?? new List<TreeViewItemData<FeatureFileTreeNode>>();
        excluded = children.Count > 0 && children.All(child => Apply(child, parsedFeatures));
    }

    item.data.FullyExcluded = excluded;
    return excluded;
}
```

Requires `using HamerSoft.Pickle.Editor.Parsing;` added to this file's usings for `PickleFeature`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureFileTreeTests`
Expected: PASS (all tests, old and new).

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/FeatureFileTree.cs Tests/Editor/Tooling/FeatureBrowser/FeatureFileTreeTests.cs
git commit -m "feat: roll up FullyExcluded flags from files to folders"
```

---

### Task 4: Wire the cache and flags into the window; render dimming

**Files:**
- Modify: `Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs`
- Test: `Tests/Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindowTests.cs`

**Interfaces:**
- Consumes: Task 2's `FeatureParseCache.Build(IReadOnlyList<string>, Func<string,string>)`, Task 3's `FeatureFileTree.ApplyExclusionFlags(IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>>, IReadOnlyDictionary<string, PickleFeature>)` and `FeatureFileTreeNode.FullyExcluded`.
- Produces: `internal IReadOnlyDictionary<string, PickleFeature> ParsedFeatureCache { get; }` (new, exposed for tests, mirrors the existing `CurrentTreeRoots` exposure pattern).

Note on test boundary: no existing test in this file inspects a rendered tree-row `Label`'s content (not even the existing `Name` text) - `TreeView` virtualizes row creation and this codebase's established testing boundary stops at `CurrentTreeRoots`'s node data, not at bound visual elements. This task's tests follow that same boundary: they assert on `CurrentTreeRoots`/`ParsedFeatureCache`, not on a rendered `Label.style.opacity` inside a tree row.

- [ ] **Step 1: Write the failing tests**

Add to `FeatureFileBrowserWindowTests.cs`:

```csharp
[Test]
public void CreateGUI_PopulatesParsedFeatureCache_ForDiscoveredFiles()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        Assert.IsTrue(window.ParsedFeatureCache.ContainsKey(tempPath));
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void CreateGUI_NoFilterSet_NoNodeFullyExcluded()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        var fileNode = window.CurrentTreeRoots[0].data;
        Assert.IsFalse(fileNode.FullyExcluded);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void CreateGUI_PersistedFilterSet_FileFullyExcluded_NodeFlagTrueAfterCreateGUI()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => "@smoke";
        window.PersistExpression = v => { };
        window.CreateGUI();

        Assert.IsTrue(window.CurrentTreeRoots[0].data.FullyExcluded);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void RefreshTree_UpdatedFileContent_RecomputesFlags()
{
    PickleTagFilter.Expression = "@smoke";
    var tempPath = WriteTempFeature("Feature: X\n  @smoke\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();
        Assert.IsFalse(window.CurrentTreeRoots[0].data.FullyExcluded);

        File.WriteAllText(tempPath, "Feature: X\n  @other\n  Scenario: Y\n");
        window.RefreshTree();

        Assert.IsTrue(window.CurrentTreeRoots[0].data.FullyExcluded);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void RefreshTree_MalformedFile_OmittedFromCache_NodeFlagFalse()
{
    PickleTagFilter.Expression = "@smoke";
    var tempPath = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();

        Assert.IsFalse(window.ParsedFeatureCache.ContainsKey(tempPath));
        Assert.IsFalse(window.CurrentTreeRoots[0].data.FullyExcluded);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void ApplyTagFilterExpression_ChangingFilter_RecomputesFlags_WithoutReparsing()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        var resolveCalls = 0;
        window.ResolveAbsolutePath = p => { resolveCalls++; return p; };
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();
        var callsAfterCreateGui = resolveCalls;
        Assert.IsFalse(window.CurrentTreeRoots[0].data.FullyExcluded);

        window.ApplyTagFilterExpression("@smoke");

        Assert.IsTrue(window.CurrentTreeRoots[0].data.FullyExcluded);
        Assert.AreEqual(callsAfterCreateGui, resolveCalls,
            "Changing the filter must reuse the cached parsed features, not re-resolve/re-parse files.");
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void ApplyTagFilterExpression_ClearedFilter_ResetsAllNodeFlagsToFalse()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();
        window.ApplyTagFilterExpression("@smoke");
        Assert.IsTrue(window.CurrentTreeRoots[0].data.FullyExcluded);

        window.ApplyTagFilterExpression("");

        Assert.IsFalse(window.CurrentTreeRoots[0].data.FullyExcluded);
    }
    finally { File.Delete(tempPath); }
}

[Test]
public void ApplyTagFilterExpression_InvalidExpression_NodeFlagsUnchanged()
{
    var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
    try
    {
        var window = CreateWindow();
        window.DiscoverFeatureFiles = () => new[] { tempPath };
        window.ResolveAbsolutePath = p => p;
        window.ReadPersistedExpression = () => null;
        window.CreateGUI();
        window.ApplyTagFilterExpression("@smoke");
        Assert.IsTrue(window.CurrentTreeRoots[0].data.FullyExcluded);

        window.ApplyTagFilterExpression("@smoke and");

        Assert.IsTrue(window.CurrentTreeRoots[0].data.FullyExcluded,
            "An invalid expression must never change the active filter, so flags computed from the old filter must stand.");
    }
    finally { File.Delete(tempPath); }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureFileBrowserWindowTests`
Expected: FAIL (compile error - `window.ParsedFeatureCache` does not exist yet; behavioral assertions also fail once it compiles).

- [ ] **Step 3: Implement in `Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs`**

Add `internal IReadOnlyDictionary<string, PickleFeature> ParsedFeatureCache { get; private set; } = new Dictionary<string, PickleFeature>();` (needs `using HamerSoft.Pickle.Editor.Parsing;`, already present via `GherkinDocumentLoader`/`PickleParseException` usage).

In `CreateGUI()`, replace:
```csharp
CurrentTreeRoots = FeatureFileTree.Build(DiscoverFeatureFiles());
```
with:
```csharp
var featureFilePaths = DiscoverFeatureFiles();
CurrentTreeRoots = FeatureFileTree.Build(featureFilePaths);
ParsedFeatureCache = FeatureParseCache.Build(featureFilePaths, ResolveAbsolutePath);
FeatureFileTree.ApplyExclusionFlags(CurrentTreeRoots, ParsedFeatureCache);
```
(This must run before `TreeViewElement.SetRootItems(...)`/`.Rebuild()`, same as today - only the two new lines are inserted.)

Apply the identical three-line replacement in `RefreshTree()` (currently `CurrentTreeRoots = FeatureFileTree.Build(DiscoverFeatureFiles());`).

In `ApplyTagFilterExpression(string rawValue)`, right before the existing final `OnFeatureFileSelected(SelectedNode);` line, add:
```csharp
FeatureFileTree.ApplyExclusionFlags(CurrentTreeRoots, ParsedFeatureCache);
TreeViewElement.Rebuild();
```
(This reuses the already-built `ParsedFeatureCache` - no `DiscoverFeatureFiles()`/`ResolveAbsolutePath` call here, satisfying the no-reparse-on-keystroke constraint. It runs regardless of whether the new expression was valid, which is correct: on an invalid expression `PickleTagFilter.Expression` is untouched, so re-applying flags from the unchanged filter is a no-op in effect, not a behavior change.)

Update the `TreeView` construction's `bindItem`:
```csharp
bindItem = (element, index) =>
{
    var node = TreeViewElement.GetItemDataForIndex<FeatureFileTreeNode>(index);
    var label = (Label)element;
    label.text = node.Name;
    label.style.opacity = node.FullyExcluded ? 0.5f : 1f;
},
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser.FeatureFileBrowserWindowTests`
Expected: PASS (all tests in the file, old and new).

- [ ] **Step 5: Run the full Edit Mode test suite for this package**

Run: `Unity Test Runner (Edit Mode) -> HamerSoft.Pickle.Tests.Editor` (whole assembly)
Expected: PASS (no regressions in `ScenarioFilterAnnotatorTests`, `FeatureFileChangeWatcherTests`, `FeatureFileDiscoveryTests`, etc.)

- [ ] **Step 6: Commit**

```bash
git add Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs Tests/Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindowTests.cs
git commit -m "feat: dim fully-excluded files/folders in the Feature File Browser tree"
```
