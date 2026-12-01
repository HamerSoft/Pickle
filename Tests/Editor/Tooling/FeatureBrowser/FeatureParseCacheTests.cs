using System;
using System.Collections.Generic;
using System.IO;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureParseCacheTests
    {
        [Test]
        public void Build_EmptyInput_ReturnsEmptyDictionary()
        {
            var result = FeatureParseCache.Build(Array.Empty<string>(), p => p);
            Assert.AreEqual(0, result.Count);
        }

        [Test]
        public void Build_ValidFile_IncludesParsedFeatureKeyedByAssetPath()
        {
            var path = WriteTempFeature("Feature: X\n  Scenario: Y\n");
            try
            {
                var result = FeatureParseCache.Build(new[] { path }, p => p);
                Assert.IsTrue(result.ContainsKey(path));
                Assert.AreEqual("X", result[path].Name);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void Build_MalformedFile_OmitsItFromCache_DoesNotThrow()
        {
            var path = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
            try
            {
                IReadOnlyDictionary<string, PickleFeature> result = null;
                Assert.DoesNotThrow(() => result = FeatureParseCache.Build(new[] { path }, p => p));
                Assert.IsFalse(result.ContainsKey(path));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void Build_MixOfValidAndInvalid_OnlyValidIncluded()
        {
            var good = WriteTempFeature("Feature: Good\n  Scenario: Y\n");
            var bad = WriteTempFeature("Feature\nSscenario ::: not gherkin\n");
            try
            {
                var result = FeatureParseCache.Build(new[] { good, bad }, p => p);
                Assert.IsTrue(result.ContainsKey(good));
                Assert.IsFalse(result.ContainsKey(bad));
            }
            finally { File.Delete(good); File.Delete(bad); }
        }

        private static string WriteTempFeature(string contents)
        {
            var path = Path.Combine(Path.GetTempPath(), $"pickle_parsecache_test_{Guid.NewGuid():N}.feature");
            File.WriteAllText(path, contents);
            return path;
        }
    }
}
