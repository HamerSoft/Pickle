using System;
using System.IO;
using System.Linq;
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

        [Test]
        public void Load_FlattensScenariosNestedInARule_WithTheRulesBackgroundAndTags()
        {
            var feature = LoadText(
                "Feature: Rules\n" +
                "  Background:\n    Given feature background\n" +
                "  Scenario: Top level\n    Given top step\n" +
                "  @ruletag\n  Rule: Some rule\n" +
                "    Background:\n      Given rule background\n" +
                "    Scenario: Inside rule\n      Given rule step\n" +
                "    Scenario: Also inside rule\n      Given rule step two\n");

            CollectionAssert.AreEqual(new[] { "Top level", "Inside rule", "Also inside rule" },
                feature.Scenarios.Select(s => s.Name).ToArray());
            CollectionAssert.AreEqual(new[] { "feature background" }, feature.Background.Select(s => s.Text).ToArray());
            CollectionAssert.AreEqual(new[] { "top step" }, feature.Scenarios[0].Steps.Select(s => s.Text).ToArray());
            CollectionAssert.AreEqual(new[] { "rule background", "rule step" },
                feature.Scenarios[1].Steps.Select(s => s.Text).ToArray());
            CollectionAssert.Contains(feature.Scenarios[2].Tags.ToArray(), "@ruletag");
            CollectionAssert.DoesNotContain(feature.Scenarios[0].Tags.ToArray(), "@ruletag");
        }

        [TestCase("")]
        [TestCase("   \n\n  ")]
        [TestCase("# just a comment\n# another one\n")]
        public void Load_ReturnsAnEmptyFeature_ForAFeatureLessFile(string content)
        {
            var feature = LoadText(content);
            Assert.IsNull(feature.Name);
            Assert.AreEqual(0, feature.Background.Count);
            Assert.AreEqual(0, feature.Scenarios.Count);
            Assert.AreEqual(0, feature.Tags.Count);
        }

        [Test]
        public void Load_PreservesADocStringsMediaType()
        {
            var feature = LoadText(
                "Feature: F\n  Scenario: S\n    Given a step\n      \"\"\"json\n      {\"a\":1}\n      \"\"\"\n");
            Assert.AreEqual("json", feature.Scenarios[0].Steps[0].DocStringMediaType);
        }

        [Test]
        public void Load_DocStringMediaType_IsNull_WhenNoneIsWritten()
        {
            var feature = LoadText(
                "Feature: F\n  Scenario: S\n    Given a step\n      \"\"\"\n      plain\n      \"\"\"\n");
            Assert.IsNull(feature.Scenarios[0].Steps[0].DocStringMediaType);
        }

        [Test]
        public void Load_SetsRuleBackgroundStepCount_ForAScenarioInsideARule_AndZeroOutsideOne()
        {
            var feature = LoadText(
                "Feature: Rules\n" +
                "  Scenario: Top level\n    Given top step\n" +
                "  Rule: Some rule\n" +
                "    Background:\n      Given rule background one\n      Given rule background two\n" +
                "    Scenario: Inside rule\n      Given rule step\n");

            Assert.AreEqual(0, feature.Scenarios[0].RuleBackgroundStepCount, "top-level scenario has no Rule Background");
            Assert.AreEqual(2, feature.Scenarios[1].RuleBackgroundStepCount);
        }

        [Test]
        public void Load_RuleBackgroundStepCount_IsZero_ForAnOrdinaryTopLevelScenario()
        {
            var feature = LoadText("Feature: F\n  Scenario: S\n    Given a step\n");
            Assert.AreEqual(0, feature.Scenarios[0].RuleBackgroundStepCount);
        }

        [Test]
        public void Load_ConcatenatesTheRowsOfEveryExamplesBlock()
        {
            var feature = LoadText(
                "Feature: Multi examples\n" +
                "  Scenario Outline: O\n    Given value <v>\n" +
                "    Examples: first\n      | v |\n      | 1 |\n      | 2 |\n" +
                "    @second\n    Examples: second\n      | v |\n      | 3 |\n");

            var examples = feature.Scenarios.Single().Examples;
            CollectionAssert.AreEqual(new[] { "1", "2", "3" }, examples.Rows.Select(r => r["v"]).ToArray());
        }

        private static PickleFeature LoadText(string gherkin)
        {
            var path = Path.Combine(Path.GetTempPath(), "pickle_loader_" + Guid.NewGuid().ToString("N") + ".feature");
            File.WriteAllText(path, gherkin);
            try
            {
                return GherkinDocumentLoader.Load(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static string FixturePath(string fileName, [CallerFilePath] string callerFilePath = "")
        {
            var parsingTestsDirectory = Path.GetDirectoryName(callerFilePath);
            var fixturesDirectory = Path.GetFullPath(Path.Combine(parsingTestsDirectory, "..", "Fixtures"));
            return Path.Combine(fixturesDirectory, fileName);
        }
    }
}
