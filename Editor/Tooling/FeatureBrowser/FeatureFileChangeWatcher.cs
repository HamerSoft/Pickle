using System;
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
            // Four plain loops instead of a LINQ Concat/Any chain: this runs on every asset-import
            // batch (any asset change in the project at all), and Concat allocates a wrapper
            // enumerable per call, chained three times, for what is otherwise a handful of string
            // comparisons.
            return AnyIsFeatureFile(imported) || AnyIsFeatureFile(deleted) || AnyIsFeatureFile(moved) ||
                   AnyIsFeatureFile(movedFrom);
        }

        private static bool AnyIsFeatureFile(string[] paths)
        {
            foreach (var path in paths)
            {
                if (FeatureFileDiscovery.IsFeatureFile(path))
                {
                    return true;
                }
            }

            return false;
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
