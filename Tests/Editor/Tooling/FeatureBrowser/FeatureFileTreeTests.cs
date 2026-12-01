using System;
using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureFileTreeTests
    {
        [Test]
        public void Build_GroupsByFolder_FoldersBeforeFiles_OrdinalWithinEachGroup()
        {
            var result = FeatureFileTree.Build(new[]
            {
                "Packages/p/D.feature",
                "Assets/A/C.feature",
                "Assets/A/B.feature",
            });

            // two roots, ordinal: "Assets" before "Packages"
            Assert.AreEqual(2, result.Count);
            Assert.AreEqual("Assets", result[0].data.Name);
            Assert.AreEqual("Packages", result[1].data.Name);

            var assetsChildren = result[0].children.ToList();
            Assert.AreEqual(1, assetsChildren.Count);
            Assert.AreEqual("A", assetsChildren[0].data.Name);

            var featureFiles = assetsChildren[0].children.Select(c => c.data.Name).ToList();
            CollectionAssert.AreEqual(new[] { "B.feature", "C.feature" }, featureFiles);
        }

        [Test]
        public void Build_EmptyInput_ReturnsEmptyTree()
        {
            CollectionAssert.IsEmpty(FeatureFileTree.Build(Array.Empty<string>()));
        }

        [Test]
        public void Build_DuplicateFilenamesInDifferentFolders_KeepDistinctAssetPaths()
        {
            var result = FeatureFileTree.Build(new[] { "Assets/X/Dup.feature", "Assets/Y/Dup.feature" });

            var leafPaths = Flatten(result).Where(n => n.IsFile).Select(n => n.AssetPath);
            CollectionAssert.AreEquivalent(new[] { "Assets/X/Dup.feature", "Assets/Y/Dup.feature" }, leafPaths);
        }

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
        public void ApplyExclusionFlags_NonExcludedSiblingPrecedesExcludedFolderSubtree_SetsTrueOnSkippedSubtree()
        {
            // Regression test for a short-circuiting `children.All(child => Apply(...))`: if a non-excluded
            // sibling is iterated before an excluded folder subtree, All() would stop early and leave that
            // subtree's own FullyExcluded flag unset. Build() always sorts folders before files, so this
            // ordering (file, then folder) is constructed by hand rather than via Build().
            PickleTagFilter.Expression = "@keep";

            var twoFeature = new TreeViewItemData<FeatureFileTreeNode>(2,
                new FeatureFileTreeNode("Two.feature", "Assets/A/B/Two.feature"));
            var folderB = new TreeViewItemData<FeatureFileTreeNode>(1,
                new FeatureFileTreeNode("B", null), new List<TreeViewItemData<FeatureFileTreeNode>> { twoFeature });
            var oneFeature = new TreeViewItemData<FeatureFileTreeNode>(0,
                new FeatureFileTreeNode("One.feature", "Assets/A/One.feature"));
            var folderA = new TreeViewItemData<FeatureFileTreeNode>(3,
                new FeatureFileTreeNode("A", null),
                new List<TreeViewItemData<FeatureFileTreeNode>> { oneFeature, folderB });

            var cache = new Dictionary<string, PickleFeature>
            {
                ["Assets/A/One.feature"] = IncludedFeature(),
                ["Assets/A/B/Two.feature"] = ExcludedFeature(),
            };

            FeatureFileTree.ApplyExclusionFlags(new[] { folderA }, cache);

            Assert.IsTrue(folderB.data.FullyExcluded);
        }

        [Test]
        public void ApplyExclusionFlags_EmptyRoots_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => FeatureFileTree.ApplyExclusionFlags(
                Array.Empty<TreeViewItemData<FeatureFileTreeNode>>(), new Dictionary<string, PickleFeature>()));
        }

        [Test]
        public void ApplyExclusionFlags_MalformedActiveFilterExpression_DoesNotThrow_FlagsResetToFalse()
        {
            // PickleTagFilter.Matches parses the active expression lazily; a malformed expression (e.g. from
            // a bad PICKLE_TAG_FILTER environment variable, which this static field mirrors) surfaces here
            // as a PickleTagExpressionException on any file that has scenarios. Since the expression is
            // global, this is deterministic for the whole pass, so this must fail open - "nothing excluded"
            // for every node - rather than letting the exception escape and leave a partially-flagged tree.
            PickleTagFilter.Expression = "@keep and";
            var roots = FeatureFileTree.Build(new[] { "Assets/A/One.feature" });
            var cache = new Dictionary<string, PickleFeature> { ["Assets/A/One.feature"] = ExcludedFeature() };

            Assert.DoesNotThrow(() => FeatureFileTree.ApplyExclusionFlags(roots, cache));

            var folderA = roots[0].children.First(c => c.data.Name == "A");
            var fileNode = folderA.children.First(c => c.data.Name == "One.feature");
            Assert.IsFalse(roots[0].data.FullyExcluded);
            Assert.IsFalse(folderA.data.FullyExcluded);
            Assert.IsFalse(fileNode.data.FullyExcluded);
        }

        private static IEnumerable<FeatureFileTreeNode> Flatten(IEnumerable<TreeViewItemData<FeatureFileTreeNode>> items)
        {
            foreach (var item in items)
            {
                yield return item.data;
                if (item.children == null)
                {
                    continue;
                }

                foreach (var child in Flatten(item.children))
                {
                    yield return child;
                }
            }
        }
    }
}
