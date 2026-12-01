using System;
using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Execution;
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
        /// <remarks>
        /// <see cref="PickleTagFilter.Matches"/> parses the active filter expression lazily (it may come from the
        /// <c>PICKLE_TAG_FILTER</c> environment variable, outside this method's control), so a malformed expression
        /// can surface here as a <see cref="PickleTagExpressionException"/> on any file that has scenarios. Since the
        /// expression is global, that exception is deterministic for the whole pass - every remaining file would
        /// throw the same way - so on catch this treats the ENTIRE pass as "nothing excluded" (consistent with how
        /// <see cref="FeatureFileBrowserWindow.OnFeatureFileSelected"/> already treats a malformed Gherkin document:
        /// swallow it and fall back to an unannotated/unflagged view) rather than leaving a partially-flagged tree.
        /// </remarks>
        internal static void ApplyExclusionFlags(IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> roots,
            IReadOnlyDictionary<string, PickleFeature> parsedFeatures)
        {
            try
            {
                foreach (var root in roots)
                {
                    Apply(root, parsedFeatures);
                }
            }
            catch (PickleTagExpressionException)
            {
                ResetFlags(roots);
            }
        }

        private static void ResetFlags(IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> items)
        {
            foreach (var item in items)
            {
                item.data.FullyExcluded = false;
                if (item.children != null)
                {
                    ResetFlags(item.children.ToList());
                }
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
