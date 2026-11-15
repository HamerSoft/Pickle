using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// A node in the feature file browser tree: either a folder (<see cref="AssetPath"/> is null) or a feature file.
    /// </summary>
    internal sealed class FeatureFileTreeNode
    {
        internal FeatureFileTreeNode(string name, string assetPath)
        {
            Name = name;
            AssetPath = assetPath;
        }

        internal string Name { get; }

        /// <summary>
        /// Full asset path of a feature file, or null for a folder node.
        /// </summary>
        internal string AssetPath { get; }

        internal bool IsFile => AssetPath != null;
    }

    /// <summary>
    /// Turns a flat list of asset paths into a folder hierarchy for a UI Toolkit <see cref="TreeView"/>.
    /// </summary>
    internal static class FeatureFileTree
    {
        private const char Separator = '/';

        /// <summary>
        /// Builds the tree. Within each folder, sub-folders come before files, and each group is sorted ordinally by name.
        /// </summary>
        internal static IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> Build(IReadOnlyList<string> featureFilePaths)
        {
            var nodesByPath = new Dictionary<string, MutableNode>(StringComparer.Ordinal);
            var roots = new List<MutableNode>();

            foreach (var assetPath in featureFilePaths)
            {
                var segments = assetPath.Split(Separator);
                string cumulativePath = null;
                MutableNode parent = null;

                for (var i = 0; i < segments.Length; i++)
                {
                    cumulativePath = cumulativePath == null ? segments[i] : cumulativePath + Separator + segments[i];

                    if (!nodesByPath.TryGetValue(cumulativePath, out var node))
                    {
                        var isLeaf = i == segments.Length - 1;
                        node = new MutableNode(new FeatureFileTreeNode(segments[i], isLeaf ? assetPath : null));
                        nodesByPath[cumulativePath] = node;
                        (parent == null ? roots : parent.Children).Add(node);
                    }

                    parent = node;
                }
            }

            var nextId = 0;
            return ToItems(roots, ref nextId);
        }

        private static List<TreeViewItemData<FeatureFileTreeNode>> ToItems(List<MutableNode> nodes, ref int nextId)
        {
            var items = new List<TreeViewItemData<FeatureFileTreeNode>>(nodes.Count);
            foreach (var node in Sort(nodes))
            {
                var id = nextId++;
                items.Add(node.Children.Count == 0
                    ? new TreeViewItemData<FeatureFileTreeNode>(id, node.Data)
                    : new TreeViewItemData<FeatureFileTreeNode>(id, node.Data, ToItems(node.Children, ref nextId)));
            }

            return items;
        }

        private static List<MutableNode> Sort(List<MutableNode> nodes)
        {
            return nodes
                .OrderBy(node => node.Data.IsFile)
                .ThenBy(node => node.Data.Name, StringComparer.Ordinal)
                .ToList();
        }

        private sealed class MutableNode
        {
            internal MutableNode(FeatureFileTreeNode data)
            {
                Data = data;
            }

            internal FeatureFileTreeNode Data { get; }

            internal List<MutableNode> Children { get; } = new List<MutableNode>();
        }
    }
}
