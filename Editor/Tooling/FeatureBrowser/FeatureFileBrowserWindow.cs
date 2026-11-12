using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Editor window that browses every <c>.feature</c> file in the project in a folder tree, previewing the
    /// selected file's Gherkin source with keyword highlighting, and refreshing itself when feature files change
    /// on disk.
    /// </summary>
    internal sealed class FeatureFileBrowserWindow : EditorWindow
    {
        private const float TreePaneWidth = 250f;

        /// <summary>
        /// Finds every <c>.feature</c> file in the project. Defaults to <see cref="FeatureFileDiscovery.FindFeatureFiles"/>;
        /// overridable in tests.
        /// </summary>
        internal Func<IReadOnlyList<string>> DiscoverFeatureFiles = FeatureFileDiscovery.FindFeatureFiles;

        /// <summary>
        /// Resolves a project-relative asset path (<c>"Assets/..."</c>/<c>"Packages/..."</c>) to an absolute
        /// filesystem path for reading. Defaults to resolving against the project root; overridable in tests.
        /// </summary>
        internal Func<string, string> ResolveAbsolutePath = ResolveAgainstProjectRoot;

        internal FeatureFileTreeNode SelectedNode { get; private set; }

        internal TreeView TreeViewElement { get; private set; }

        internal ScrollView PreviewScrollView { get; private set; }

        internal IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> CurrentTreeRoots { get; private set; } =
            Array.Empty<TreeViewItemData<FeatureFileTreeNode>>();

        [MenuItem("Pickle/Feature File Browser")]
        private static void Open()
        {
            GetWindow<FeatureFileBrowserWindow>("Feature File Browser");
        }

        private void OnEnable()
        {
            FeatureFileChangeWatcher.FeatureFilesChanged += RefreshTree;
        }

        private void OnDisable()
        {
            FeatureFileChangeWatcher.FeatureFilesChanged -= RefreshTree;
        }

        internal void CreateGUI()
        {
            CurrentTreeRoots = FeatureFileTree.Build(DiscoverFeatureFiles());

            var splitView = new TwoPaneSplitView(0, TreePaneWidth, TwoPaneSplitViewOrientation.Horizontal);
            rootVisualElement.Add(splitView);

            TreeViewElement = new TreeView
            {
                makeItem = () => new Label(),
                bindItem = (element, index) => ((Label)element).text = TreeViewElement.GetItemDataForIndex<FeatureFileTreeNode>(index).Name,
            };
            // TreeView.SetRootItems needs IList<T>; FeatureFileTree.Build only promises IReadOnlyList<T>, so
            // materialize a list rather than casting and coupling to its concrete return type.
            TreeViewElement.SetRootItems(CurrentTreeRoots.ToList());
            TreeViewElement.selectionChanged += selectedItems =>
            {
                FeatureFileTreeNode selected = null;
                foreach (var item in selectedItems)
                {
                    selected = item as FeatureFileTreeNode;
                    break;
                }

                OnFeatureFileSelected(selected);
            };
            TreeViewElement.Rebuild();
            splitView.Add(TreeViewElement);

            var rightPane = new VisualElement();
            var previewHeader = new VisualElement { name = "preview-header" };
            PreviewScrollView = new ScrollView();
            rightPane.Add(previewHeader);
            rightPane.Add(PreviewScrollView);
            splitView.Add(rightPane);
        }

        internal void RefreshTree()
        {
            CurrentTreeRoots = FeatureFileTree.Build(DiscoverFeatureFiles());
            TreeViewElement.SetRootItems(CurrentTreeRoots.ToList());
            TreeViewElement.Rebuild(); // RefreshTree needs an explicit Rebuild since it's called outside CreateGUI's initial build.
        }

        internal void OnFeatureFileSelected(FeatureFileTreeNode node)
        {
            SelectedNode = node;
            PreviewScrollView.Clear();

            if (node == null || !node.IsFile)
            {
                return;
            }

            var absolutePath = ResolveAbsolutePath(node.AssetPath);
            var text = File.ReadAllText(absolutePath);
            // Strip at most one trailing newline (as most editors save) so it doesn't produce a spurious
            // blank final line in the preview; further trailing blank lines in the file are real content
            // and must stay, so this is deliberately not TrimEnd('\n').
            if (text.EndsWith("\n", StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - 1);
            }

            var lines = text.Split('\n');
            foreach (var line in lines)
            {
                PreviewScrollView.Add(new Label(GherkinLineRenderer.ToRichText(line)) { enableRichText = true });
            }
        }

        private static string ResolveAgainstProjectRoot(string assetPath)
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projectRoot, assetPath);
        }
    }
}
