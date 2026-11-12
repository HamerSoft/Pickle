using System;
using System.IO;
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
