using System;
using System.Collections.Generic;
using System.Linq;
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
