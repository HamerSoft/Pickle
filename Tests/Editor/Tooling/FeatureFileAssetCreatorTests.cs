using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class FeatureFileAssetCreatorTests
    {
        [Test]
        public void BuildContent_TitlesTheFeatureAfterTheGivenName()
        {
            var content = FeatureFileAssetCreator.BuildContent("Inventory pickup");

            Assert.AreEqual("Feature: Inventory pickup\n\n  Scenario: \n    Given \n", content);
        }

        [Test]
        public void BuildContent_WithEmptyName_StillProducesAFeatureLine()
        {
            var content = FeatureFileAssetCreator.BuildContent(string.Empty);

            Assert.AreEqual("Feature: \n\n  Scenario: \n    Given \n", content);
        }
    }
}
