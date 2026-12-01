using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureFileBrowserWindowTests
    {
        // Windows are EditorWindow/ScriptableObject instances that subscribe to the static
        // FeatureFileChangeWatcher.FeatureFilesChanged event in OnEnable; without an explicit destroy they'd
        // leak for the lifetime of the test session. CreateWindow() tracks every instance a test creates so
        // TearDown can clean them all up.
        private readonly List<FeatureFileBrowserWindow> _windows = new List<FeatureFileBrowserWindow>();

        [TearDown]
        public void TearDown()
        {
            PickleTagFilter.Expression = null;
            foreach (var window in _windows)
            {
                if (window != null)
                {
                    UnityEngine.Object.DestroyImmediate(window);
                }
            }

            _windows.Clear();
        }

        private FeatureFileBrowserWindow CreateWindow()
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            _windows.Add(window);
            return window;
        }

        [Test]
        public void CreateGUI_BuildsExpectedStructure()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            Assert.IsNotNull(window.rootVisualElement.Q<TwoPaneSplitView>());
            Assert.IsNotNull(window.TreeViewElement);
            Assert.IsNotNull(window.PreviewScrollView);
        }

        [Test]
        public void CreateGUI_SplitViewFillsTheWindow_InsteadOfCollapsingToContentHeight()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            Assert.IsNotNull(window.SplitView);
            Assert.AreEqual(1f, window.SplitView.style.flexGrow.value);
        }

        [Test]
        public void CreateGUI_TreeViewIsNotADirectSplitViewChild_ItsWrapperIsTheFixedPane()
        {
            // TreeView resets its own flex-basis to 0 when added directly as a TwoPaneSplitView pane,
            // collapsing it to zero width regardless of the split view's fixedPaneInitialDimension
            // (confirmed by isolating a bare TreeView vs. a plain VisualElement as the fixed pane).
            // TreeViewElement must therefore sit inside a plain wrapper that IS the split view's direct
            // child, with the TreeView filling that wrapper instead.
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            var directChildren = window.SplitView.Children().ToList();
            Assert.IsFalse(directChildren.Contains(window.TreeViewElement),
                "TreeView must not be a direct child of the split view.");

            var treeWrapper = window.TreeViewElement.parent;
            Assert.AreSame(window.SplitView, treeWrapper.parent);
            Assert.AreEqual(1f, window.TreeViewElement.style.flexGrow.value);
        }

        [Test]
        public void OnFeatureFileSelected_Null_ShowsPlaceholderPreview_EmptyScrollView()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            window.OnFeatureFileSelected(null);

            Assert.AreEqual(0, window.PreviewScrollView.childCount);
        }

        [Test]
        public void OnFeatureFileSelected_FolderNode_ShowsPlaceholderPreview_EmptyScrollView()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            var folderNode = new FeatureFileTreeNode("SomeFolder", assetPath: null);
            window.OnFeatureFileSelected(folderNode);

            Assert.AreEqual(0, window.PreviewScrollView.childCount);
        }

        [Test]
        public void OnFeatureFileSelected_FileNode_RendersOneLabelPerLine_WithHighlighting()
        {
            var tempPath = Path.Combine(Path.GetTempPath(), $"pickle_browser_test_{Guid.NewGuid():N}.feature");
            File.WriteAllText(tempPath, "Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.ResolveAbsolutePath = p => p; // identity: let the node's AssetPath be the real temp file's absolute path
                window.CreateGUI();

                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

                Assert.AreEqual(2, window.PreviewScrollView.childCount);
                var firstLabel = (Label)window.PreviewScrollView[0];
                Assert.IsTrue(firstLabel.enableRichText);
                Assert.AreEqual(GherkinLineRenderer.ToRichText("Feature: X"), firstLabel.text);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void OnFeatureFileSelected_CrlfFile_NormalizesLineEndings_NoTrailingCarriageReturn_SingleTrailingBlankLineTrimmed()
        {
            var tempPath = WriteTempFeature("Feature: X\r\n  Scenario: Y\r\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.ResolveAbsolutePath = p => p;
                window.CreateGUI();

                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

                // Exactly 2 lines: the lone trailing CRLF is trimmed (not left as a spurious 3rd blank line),
                // and neither rendered line carries a trailing '\r'.
                Assert.AreEqual(2, window.PreviewScrollView.childCount);
                Assert.AreEqual(GherkinLineRenderer.ToRichText("Feature: X"),
                    ((Label)window.PreviewScrollView[0]).text);
                Assert.AreEqual(GherkinLineRenderer.ToRichText("  Scenario: Y"),
                    ((Label)window.PreviewScrollView[1]).text);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void DuplicateFilenames_DifferentFolders_PreviewTheirOwnDistinctContent()
        {
            var pathA = WriteTempFeature("Feature: A content\n");
            var pathB = WriteTempFeature("Feature: B content\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.ResolveAbsolutePath = p => p;
                window.CreateGUI();

                window.OnFeatureFileSelected(new FeatureFileTreeNode("Dup.feature", pathA));
                var textA = ((Label)window.PreviewScrollView[0]).text;

                window.OnFeatureFileSelected(new FeatureFileTreeNode("Dup.feature", pathB));
                var textB = ((Label)window.PreviewScrollView[0]).text;

                Assert.AreNotEqual(textA, textB);
            }
            finally
            {
                File.Delete(pathA);
                File.Delete(pathB);
            }
        }

        [Test]
        public void RefreshTree_ZeroFeatureFiles_LeavesTreeEmpty_DoesNotThrow()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            Assert.DoesNotThrow(() => window.RefreshTree());
            CollectionAssert.IsEmpty(window.CurrentTreeRoots);
        }

        [Test]
        public void RefreshTree_BeforeCreateGUI_DoesNotThrow()
        {
            var window = CreateWindow();

            Assert.DoesNotThrow(() => window.RefreshTree());
        }

        [Test]
        public void RefreshTree_PreservesSelectionByPath_AndReReadsPreviewContent()
        {
            var tempPath = WriteTempFeature("Feature: Original\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { tempPath };
                window.ResolveAbsolutePath = p => p;
                window.CreateGUI();

                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));
                Assert.AreEqual(GherkinLineRenderer.ToRichText("Feature: Original"),
                    ((Label)window.PreviewScrollView[0]).text);

                // The file changed on disk (e.g. edited externally) between selection and refresh; the same
                // asset path is still reported by discovery, so the selection should be preserved by path and
                // the preview re-read to reflect the new content.
                File.WriteAllText(tempPath, "Feature: Updated\n");
                window.RefreshTree();

                Assert.AreEqual(tempPath, window.SelectedNode?.AssetPath);
                Assert.AreEqual(GherkinLineRenderer.ToRichText("Feature: Updated"),
                    ((Label)window.PreviewScrollView[0]).text);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void RefreshTree_SelectedFileNoLongerPresent_ClearsSelectionAndPreview()
        {
            var tempPath = WriteTempFeature("Feature: Original\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { tempPath };
                window.ResolveAbsolutePath = p => p;
                window.CreateGUI();

                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));
                Assert.AreEqual(1, window.PreviewScrollView.childCount);

                // The file is gone from the next discovery result (deleted/moved).
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.RefreshTree();

                Assert.IsNull(window.SelectedNode);
                Assert.AreEqual(0, window.PreviewScrollView.childCount);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void ResolveAbsolutePath_Default_ResolvesVirtualPackagePath_ToExistingFile()
        {
            // Regression test for the Path.Combine(projectRoot, assetPath) bug: that only ever worked for an
            // embedded package physically under the project's Packages/ folder. A registry/git/file: package
            // (how this very package is installed in the test harness) lives outside the project root, under
            // a virtual Packages/<name>/... asset path, so this test deliberately does NOT override
            // ResolveAbsolutePath - it exercises the real default resolver.
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            var absolutePath = window.ResolveAbsolutePath(
                "Packages/com.hamersoft.pickle/Tests/Editor/Fixtures/SimpleFeature.feature");

            Assert.IsTrue(File.Exists(absolutePath),
                $"Default resolver produced a path that doesn't exist on disk: '{absolutePath}'");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NvimButton_EnabledState_MirrorsCheckNvimAvailable(bool available)
        {
            var tempPath = WriteTempFeature("Feature: X\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.ResolveAbsolutePath = p => p;
                window.CheckNvimAvailable = () => available;
                window.CreateGUI();

                // A file must be selected first: NvimButton's enabled state is isFileSelected && cached
                // availability, mirroring Edit/Reveal, not availability alone.
                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

                Assert.AreEqual(available, window.NvimButton.enabledSelf);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void NvimButton_StartsDisabled_EvenWhenAvailable_BeforeAnySelection()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CheckNvimAvailable = () => true;
            window.CreateGUI();

            Assert.IsFalse(window.NvimButton.enabledSelf);
        }

        [Test]
        public void ActionButtons_DisabledState_NullOrFolderSelection()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            window.OnFeatureFileSelected(new FeatureFileTreeNode("SomeFolder", assetPath: null));

            Assert.IsFalse(window.EditButton.enabledSelf);
            Assert.IsFalse(window.RevealButton.enabledSelf);
            Assert.IsFalse(window.NvimButton.enabledSelf);
        }

        [Test]
        public void ActionButtons_EnabledState_FileSelected()
        {
            var tempPath = WriteTempFeature("Feature: X\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.ResolveAbsolutePath = p => p;
                window.CheckNvimAvailable = () => true;
                window.CreateGUI();

                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

                Assert.IsTrue(window.EditButton.enabledSelf);
                Assert.IsTrue(window.RevealButton.enabledSelf);
                Assert.IsTrue(window.NvimButton.enabledSelf);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void NvimButtonClick_UsesBuiltCommand_ViaStartProcessSeam()
        {
            var tempPath = WriteTempFeature("Feature: X\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => Array.Empty<string>();
                window.ResolveAbsolutePath = p => p;
                window.CheckNvimAvailable = () => true;
                string capturedFileName = null, capturedArgs = null;
                window.StartProcess = (f, a) => { capturedFileName = f; capturedArgs = a; };
                window.CreateGUI();
                window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

                SimulateClick(window.NvimButton); // simulate the click

                Assert.IsNotNull(capturedFileName);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void EditButtonClick_StaleSelection_FileDeletedSinceRefresh_DoesNotThrow()
        {
            var tempPath = WriteTempFeature("Feature: X\n");
            File.Delete(tempPath); // gone before the click

            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.ResolveAbsolutePath = p => p;
            window.CreateGUI();
            window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

            Assert.DoesNotThrow(() => SimulateClick(window.EditButton));
        }

        [Test]
        public void EditButtonClick_FolderSelected_DoesNotThrow()
        {
            // Real UI gates Edit/Reveal/Nvim off for a folder selection (buttons stay disabled), but this
            // test's reflection-based SimulateClick bypasses that gating, exercising ResolveSelectedFileOrWarn's
            // own guard directly: SelectedNode.AssetPath is null for a folder node, so without the
            // "|| !SelectedNode.IsFile" guard this would call ResolveAbsolutePath(null).
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();
            window.OnFeatureFileSelected(new FeatureFileTreeNode("SomeFolder", assetPath: null));

            Assert.DoesNotThrow(() => SimulateClick(window.EditButton));
        }

        [Test]
        public void NvimButtonClick_NoSelectionYet_DoesNotThrow()
        {
            var window = CreateWindow();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CheckNvimAvailable = () => true;
            window.CreateGUI();

            // NvimButton is disabled (nothing selected yet), but the reflection-based SimulateClick bypasses
            // the disabled-button gating real pointer-event dispatch would apply, exactly like the other
            // SimulateClick-based tests in this file; the click handler itself must still guard safely.
            Assert.DoesNotThrow(() => SimulateClick(window.NvimButton));
        }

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
            // A clean, controlled synthetic asset path (mapped to the real temp file via ResolveAbsolutePath)
            // instead of the real absolute temp path: FeatureFileTree.Build splits on '/', and the real temp
            // path (e.g. "/tmp/pickle_browser_test_xxx.feature" on Linux/macOS) would make CurrentTreeRoots[0]
            // a FOLDER node, not the FILE node this test means to assert on.
            const string AssetPath = "Assets/A/X.feature";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();

                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsFalse(fileNode.data.FullyExcluded);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void CreateGUI_PersistedFilterSet_FileFullyExcluded_NodeFlagTrueAfterCreateGUI()
        {
            const string AssetPath = "Assets/A/X.feature";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => "@smoke";
                window.PersistExpression = v => { };
                window.CreateGUI();

                // Deliberate end-to-end proof through the real window: the FILE node and BOTH ancestor
                // FOLDER nodes ("Assets", "A") must roll up to FullyExcluded == true - not just whichever
                // single node a single-file tree's root happens to coincide with.
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();

                Assert.IsTrue(fileNode.data.FullyExcluded);
                Assert.IsTrue(folderB.data.FullyExcluded, "Folder 'A' must roll up from its fully-excluded file.");
                Assert.IsTrue(folderA.data.FullyExcluded, "Root folder 'Assets' must roll up from its fully-excluded descendant.");
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void RefreshTree_UpdatedFileContent_RecomputesFlags()
        {
            const string AssetPath = "Assets/A/X.feature";
            PickleTagFilter.Expression = "@smoke";
            var tempPath = WriteTempFeature("Feature: X\n  @smoke\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsFalse(fileNode.data.FullyExcluded);

                File.WriteAllText(tempPath, "Feature: X\n  @other\n  Scenario: Y\n");
                window.RefreshTree();

                // RefreshTree rebuilds CurrentTreeRoots from scratch, so re-walk it rather than reusing the
                // pre-refresh node references.
                folderA = window.CurrentTreeRoots[0];
                folderB = folderA.children.First();
                fileNode = folderB.children.First();
                Assert.IsTrue(fileNode.data.FullyExcluded);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void RefreshTree_MalformedFile_OmittedFromCache_NodeFlagFalse()
        {
            const string AssetPath = "Assets/A/X.feature";
            PickleTagFilter.Expression = "@smoke";
            var tempPath = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();

                Assert.IsFalse(window.ParsedFeatureCache.ContainsKey(AssetPath));
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsFalse(fileNode.data.FullyExcluded);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void ApplyTagFilterExpression_ChangingFilter_RecomputesFlags_WithoutReparsing()
        {
            const string AssetPath = "Assets/A/X.feature";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                var resolveCalls = 0;
                window.ResolveAbsolutePath = p => { resolveCalls++; return p == AssetPath ? tempPath : p; };
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();
                var callsAfterCreateGui = resolveCalls;
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsFalse(fileNode.data.FullyExcluded);

                window.ApplyTagFilterExpression("@smoke");

                // ApplyTagFilterExpression recomputes flags in place on the existing tree (it does not
                // rebuild CurrentTreeRoots), so the node references captured above are still the live nodes.
                Assert.IsTrue(fileNode.data.FullyExcluded);
                Assert.AreEqual(callsAfterCreateGui, resolveCalls,
                    "Changing the filter must reuse the cached parsed features, not re-resolve/re-parse files.");
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void ApplyTagFilterExpression_ClearedFilter_ResetsAllNodeFlagsToFalse()
        {
            const string AssetPath = "Assets/A/X.feature";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();
                window.ApplyTagFilterExpression("@smoke");
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsTrue(fileNode.data.FullyExcluded);

                window.ApplyTagFilterExpression("");

                Assert.IsFalse(fileNode.data.FullyExcluded);
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void ApplyTagFilterExpression_InvalidExpression_NodeFlagsUnchanged()
        {
            const string AssetPath = "Assets/A/X.feature";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();
                window.ApplyTagFilterExpression("@smoke");
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsTrue(fileNode.data.FullyExcluded);

                window.ApplyTagFilterExpression("@smoke and");

                Assert.IsTrue(fileNode.data.FullyExcluded,
                    "An invalid expression must never change the active filter, so flags computed from the old filter must stand.");
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void CreateGUI_InvalidActiveFilterExpression_DoesNotThrow_WindowOpensNormally()
        {
            // Simulates a malformed PICKLE_TAG_FILTER environment variable: PickleTagFilter.Expression's
            // env-var fallback is lazy (read once, on first access), so setting it directly here reproduces
            // the exact same TagExpression.Parse failure path a bad env var would hit on a fresh domain
            // reload, without needing a real environment variable in a unit test.
            const string AssetPath = "Assets/A/X.feature";
            PickleTagFilter.Expression = "@smoke and";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;

                Assert.DoesNotThrow(() => window.CreateGUI());

                Assert.IsNotNull(window.TreeViewElement);
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsFalse(fileNode.data.FullyExcluded,
                    "A malformed active filter must fail open: nothing flagged as excluded, rather than crashing.");
            }
            finally { File.Delete(tempPath); }
        }

        [Test]
        public void RefreshTree_InvalidActiveFilterExpression_DoesNotThrow()
        {
            const string AssetPath = "Assets/A/X.feature";
            var tempPath = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var window = CreateWindow();
                window.DiscoverFeatureFiles = () => new[] { AssetPath };
                window.ResolveAbsolutePath = p => p == AssetPath ? tempPath : p;
                window.ReadPersistedExpression = () => null;
                window.CreateGUI();

                // The active filter turns malformed between the initial build and a later refresh (e.g. the
                // PICKLE_TAG_FILTER env var's lazy first read happening to land here instead of at CreateGUI
                // time, or anything else that sets PickleTagFilter.Expression to a malformed string mid-session).
                PickleTagFilter.Expression = "@smoke and";

                Assert.DoesNotThrow(() => window.RefreshTree());
                var folderA = window.CurrentTreeRoots[0];
                var folderB = folderA.children.First();
                var fileNode = folderB.children.First();
                Assert.IsFalse(fileNode.data.FullyExcluded);
            }
            finally { File.Delete(tempPath); }
        }

        // Clickable.Invoke(EventBase) is `protected` on this Unity version (it was public in the plan's
        // assumed version), so the brief's exact `button.clickable.Invoke(null)` call doesn't compile here.
        // Reflection is used to invoke that same protected method, which is otherwise exactly the call
        // being tested below, to simulate a button click without going through real pointer-event dispatch.
        private static void SimulateClick(Button button)
        {
            var invoke = typeof(Clickable).GetMethod("Invoke", BindingFlags.NonPublic | BindingFlags.Instance);
            invoke.Invoke(button.clickable, new object[] { null });
        }

        // Mirrors the `Touch` helper pattern in Tests/Editor/Discovery/FeatureFileLocatorTests.cs: writes
        // `contents` to a new temp "*.feature" file and returns its absolute path.
        private static string WriteTempFeature(string contents)
        {
            var path = Path.Combine(Path.GetTempPath(), $"pickle_browser_test_{Guid.NewGuid():N}.feature");
            File.WriteAllText(path, contents);
            return path;
        }
    }
}
