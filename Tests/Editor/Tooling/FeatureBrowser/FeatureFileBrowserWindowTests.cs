using System;
using System.IO;
using System.Reflection;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureFileBrowserWindowTests
    {
        [Test]
        public void CreateGUI_BuildsExpectedStructure()
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            Assert.IsNotNull(window.rootVisualElement.Q<TwoPaneSplitView>());
            Assert.IsNotNull(window.TreeViewElement);
            Assert.IsNotNull(window.PreviewScrollView);
        }

        [Test]
        public void OnFeatureFileSelected_Null_ShowsPlaceholderPreview_EmptyScrollView()
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            window.OnFeatureFileSelected(null);

            Assert.AreEqual(0, window.PreviewScrollView.childCount);
        }

        [Test]
        public void OnFeatureFileSelected_FolderNode_ShowsPlaceholderPreview_EmptyScrollView()
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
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
                var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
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
        public void DuplicateFilenames_DifferentFolders_PreviewTheirOwnDistinctContent()
        {
            var pathA = WriteTempFeature("Feature: A content\n");
            var pathB = WriteTempFeature("Feature: B content\n");
            try
            {
                var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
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
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CreateGUI();

            Assert.DoesNotThrow(() => window.RefreshTree());
            CollectionAssert.IsEmpty(window.CurrentTreeRoots);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NvimButton_EnabledState_MirrorsCheckNvimAvailable(bool available)
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CheckNvimAvailable = () => available;
            window.CreateGUI();

            Assert.AreEqual(available, window.NvimButton.enabledSelf);
        }

        [Test]
        public void ActionButtons_DisabledState_NullOrFolderSelection()
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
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
                var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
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
                var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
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

            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.ResolveAbsolutePath = p => p;
            window.CreateGUI();
            window.OnFeatureFileSelected(new FeatureFileTreeNode("X.feature", tempPath));

            Assert.DoesNotThrow(() => SimulateClick(window.EditButton));
        }

        [Test]
        public void NvimButtonClick_NoSelectionYet_DoesNotThrow()
        {
            var window = ScriptableObject.CreateInstance<FeatureFileBrowserWindow>();
            window.DiscoverFeatureFiles = () => Array.Empty<string>();
            window.CheckNvimAvailable = () => true; // NvimButton is enabled right after CreateGUI
            window.CreateGUI();

            Assert.DoesNotThrow(() => SimulateClick(window.NvimButton));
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
