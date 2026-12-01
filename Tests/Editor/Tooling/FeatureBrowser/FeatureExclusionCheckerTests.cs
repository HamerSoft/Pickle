using System;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureExclusionCheckerTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void IsFullyExcluded_NoScenarios_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@smoke";
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>());
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_NoFilterSet_ReturnsFalse_EvenWithUnmatchedTags()
        {
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), new[] { "@other" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_AllScenariosExcluded_ReturnsTrue()
        {
            PickleTagFilter.Expression = "@keep";
            var a = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var b = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { a, b });
            Assert.IsTrue(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OneScenarioMatches_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@keep";
            var kept = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@keep" }, examples: null);
            var dropped = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { kept, dropped });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OutlineAllRowsExcluded_CountsScenarioAsExcluded_ReturnsTrue()
        {
            PickleTagFilter.Expression = "@keep";
            var examples = new PickleExamples(new[] { "n" },
                new System.Collections.Generic.IReadOnlyDictionary<string, string>[]
                    { new System.Collections.Generic.Dictionary<string, string> { ["n"] = "1" } },
                new System.Collections.Generic.IReadOnlyList<string>[] { new[] { "@drop" } });
            var scenario = new PickleScenario("Z", Array.Empty<PickleStep>(), Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsTrue(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OutlineMixedRows_ScenarioNotExcluded_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@keep";
            var rows = new System.Collections.Generic.IReadOnlyDictionary<string, string>[]
            {
                new System.Collections.Generic.Dictionary<string, string> { ["n"] = "1" },
                new System.Collections.Generic.Dictionary<string, string> { ["n"] = "2" }
            };
            var rowTags = new System.Collections.Generic.IReadOnlyList<string>[] { new[] { "@keep" }, new[] { "@drop" } };
            var examples = new PickleExamples(new[] { "n" }, rows, rowTags);
            var scenario = new PickleScenario("Z", Array.Empty<PickleStep>(), Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }

        [Test]
        public void IsFullyExcluded_OutlineWithNoRows_ScenarioNotExcluded_ReturnsFalse()
        {
            PickleTagFilter.Expression = "@keep";
            var examples = new PickleExamples(new[] { "n" },
                Array.Empty<System.Collections.Generic.IReadOnlyDictionary<string, string>>());
            var scenario = new PickleScenario("Z", Array.Empty<PickleStep>(), Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            Assert.IsFalse(FeatureExclusionChecker.IsFullyExcluded(feature));
        }
    }
}
