using System.IO;
using System.Runtime.CompilerServices;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Parsing
{
    public class GherkinDocumentLoaderTests
    {
        [Test]
        public void Load_ParsesFeatureNameScenariosAndSteps()
        {
            var feature = GherkinDocumentLoader.Load(FixturePath("SimpleFeature.feature"));
            Assert.AreEqual("Inventory pickup", feature.Name);
            Assert.AreEqual(1, feature.Scenarios.Count);
            Assert.AreEqual("the player is standing next to a gold coin", feature.Scenarios[0].Steps[0].Text);
        }

        [Test]
        public void Load_ThrowsPickleParseException_OnMalformedFeature()
        {
            Assert.Throws<PickleParseException>(() => GherkinDocumentLoader.Load(FixturePath("MalformedFeature.feature")));
        }

        private static string FixturePath(string fileName, [CallerFilePath] string callerFilePath = "")
        {
            var parsingTestsDirectory = Path.GetDirectoryName(callerFilePath);
            var fixturesDirectory = Path.GetFullPath(Path.Combine(parsingTestsDirectory, "..", "Fixtures"));
            return Path.Combine(fixturesDirectory, fileName);
        }
    }
}
