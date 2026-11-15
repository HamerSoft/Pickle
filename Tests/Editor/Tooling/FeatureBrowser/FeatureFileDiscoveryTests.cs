using System;
using System.Linq;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureFileDiscoveryTests
    {
        [TestCase("Assets/Foo.feature", true)]
        [TestCase("Assets/Nested/Foo.FEATURE", true)] // extension match is ordinal-case-insensitive
        [TestCase("Packages/com.x/Bar.feature", true)]
        [TestCase("Assets/Foo.feature.meta", false)]
        [TestCase("Library/Foo.feature", false)] // wrong root
        [TestCase("Foo.feature", false)] // no Assets/ or Packages/ prefix
        [TestCase(null, false)]
        [TestCase("", false)]
        public void IsFeatureFile_ReturnsExpected(string path, bool expected)
        {
            Assert.AreEqual(expected, FeatureFileDiscovery.IsFeatureFile(path));
        }

        [Test]
        public void FindFeatureFiles_ContainsKnownFixtures_SortedOrdinally()
        {
            var found = FeatureFileDiscovery.FindFeatureFiles();

            CollectionAssert.Contains(found, "Packages/com.hamersoft.pickle/Tests/Editor/Fixtures/SimpleFeature.feature");
            CollectionAssert.Contains(found, "Packages/com.hamersoft.pickle/Tests/Editor/Fixtures/MalformedFeature.feature");
            CollectionAssert.AreEqual(found.OrderBy(p => p, StringComparer.Ordinal), found);
        }
    }
}
