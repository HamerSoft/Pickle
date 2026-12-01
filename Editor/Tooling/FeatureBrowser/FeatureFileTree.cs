using System;
using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Parsing;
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

        /// <summary>
        /// True when the file is fully excluded by the active tag filter, or the folder has children and all of them are.
        /// </summary>
        internal bool FullyExcluded { get; set; }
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

        /// <summary>
        /// Sets <see cref="FeatureFileTreeNode.FullyExcluded"/> on every node, bottom-up. A file is flagged from its
        /// parsed feature (missing or unparsed files are not flagged); a folder is flagged only when it has children
        /// and every child is flagged.
        /// </summary>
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
                // Materialize first: LINQ All() would stop at the first non-excluded child and leave the rest unflagged.
                var childFlags = (item.children ?? Enumerable.Empty<TreeViewItemData<FeatureFileTreeNode>>())
                    .Select(child => Apply(child, parsedFeatures))
                    .ToList();
                excluded = childFlags.Count > 0 && childFlags.All(flag => flag);
            }

            item.data.FullyExcluded = excluded;
            return excluded;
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
