using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Parses each feature file once and keeps the results keyed by asset path. Files that fail to parse are
    /// omitted, so a missing key means "unknown" to the caller.
    /// </summary>
    internal static class FeatureParseCache
    {
        internal static IReadOnlyDictionary<string, PickleFeature> Build(
            IReadOnlyList<string> assetPaths,
            Func<string, string> resolveAbsolutePath)
        {
            var features = new Dictionary<string, PickleFeature>(StringComparer.Ordinal);
            foreach (var assetPath in assetPaths)
            {
                try
                {
                    features[assetPath] = GherkinDocumentLoader.Load(resolveAbsolutePath(assetPath));
                }
                catch (PickleParseException)
                {
                    // Omitted on purpose: callers treat a missing key as unknown.
                }
            }

            return features;
        }
    }
}
