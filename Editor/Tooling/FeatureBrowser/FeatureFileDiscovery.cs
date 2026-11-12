using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Finds every <c>.feature</c> file in the Unity project through the <see cref="AssetDatabase"/>.
    /// </summary>
    internal static class FeatureFileDiscovery
    {
        private const string FeatureExtension = ".feature";
        private static readonly string[] AssetRoots = { "Assets/", "Packages/" };

        /// <summary>
        /// Whether <paramref name="assetPath"/> is a <c>.feature</c> file under <c>Assets/</c> or <c>Packages/</c>.
        /// </summary>
        internal static bool IsFeatureFile(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            return assetPath.EndsWith(FeatureExtension, StringComparison.OrdinalIgnoreCase)
                   && AssetRoots.Any(root => assetPath.StartsWith(root, StringComparison.Ordinal));
        }

        /// <summary>
        /// Every <c>.feature</c> asset path in the project, sorted ordinally so the order is stable across machines.
        /// </summary>
        internal static IReadOnlyList<string> FindFeatureFiles()
        {
            return AssetDatabase.GetAllAssetPaths()
                .Where(IsFeatureFile)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();
        }
    }
}
