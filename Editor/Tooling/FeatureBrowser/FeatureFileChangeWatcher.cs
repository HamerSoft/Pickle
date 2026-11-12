using System;
using System.Linq;
using UnityEditor;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Raises <see cref="FeatureFilesChanged"/> whenever the asset pipeline adds, removes or moves a <c>.feature</c> file.
    /// </summary>
    internal sealed class FeatureFileChangeWatcher : AssetPostprocessor
    {
        internal static event Action FeatureFilesChanged;

        /// <summary>
        /// Whether any of the asset paths reported by the pipeline is a <c>.feature</c> file.
        /// </summary>
        internal static bool AnyFeatureFileTouched(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            return imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(FeatureFileDiscovery.IsFeatureFile);
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (AnyFeatureFileTouched(importedAssets, deletedAssets, movedAssets, movedFromAssetPaths))
            {
                FeatureFilesChanged?.Invoke();
            }
        }
    }
}
