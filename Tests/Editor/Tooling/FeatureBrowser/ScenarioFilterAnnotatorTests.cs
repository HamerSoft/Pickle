using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class ScenarioFilterAnnotatorTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void Annotate_NoScenarios_AllLinesNotExcluded()
        {
            PickleTagFilter.Expression = "@smoke";
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>());
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X" }, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.IsNull(result[0].Suffix);
        }

        [Test]
        public void Annotate_NoFilterSet_NothingExcluded()
        {
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), new[] { "@other" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X", "  Scenario: Y" }, feature);
            Assert.IsFalse(result[1].Excluded);
        }

        [Test]
        public void Annotate_ScenarioMatchesFilter_NotExcluded()
        {
            PickleTagFilter.Expression = "@smoke";
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), new[] { "@smoke" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X", "  Scenario: Y" }, feature);
            Assert.IsFalse(result[1].Excluded);
        }

        [Test]
        public void Annotate_ScenarioDoesNotMatchFilter_LineAndStepsExcluded_FeatureLineUnaffected()
        {
            PickleTagFilter.Expression = "@smoke";
            var step = new PickleStep("Given", "step", table: null, docString: null);
            var scenario = new PickleScenario("Y", new[] { step }, new[] { "@other" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Feature: X", "  Scenario: Y", "    Given step" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.IsTrue(result[1].Excluded);
            Assert.IsTrue(result[2].Excluded);
        }

        [Test]
        public void Annotate_UntaggedScenario_ExcludedWhenFilterRequiresATag()
        {
            PickleTagFilter.Expression = "@smoke";
            var scenario = new PickleScenario("Y", Array.Empty<PickleStep>(), Array.Empty<string>(), examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Feature: X", "  Scenario: Y" }, feature);
            Assert.IsTrue(result[1].Excluded);
        }

        [Test]
        public void Annotate_OutlineAllRowsExcluded_WholeBlockIncludingExamplesTableGreyed()
        {
            PickleTagFilter.Expression = "@keep";
            var step = new PickleStep("Given", "step <n>", table: null, docString: null);
            var examples = new PickleExamples(new[] { "n" },
                new IReadOnlyDictionary<string, string>[] { new Dictionary<string, string> { ["n"] = "1" } },
                new IReadOnlyList<string>[] { new[] { "@drop" } });
            var scenario = new PickleScenario("Z", new[] { step }, Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Scenario Outline: Z", "  Given step <n>", "  Examples:", "    | n |", "    | 1 |" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsTrue(result[0].Excluded);
            Assert.IsTrue(result[1].Excluded);
            Assert.IsTrue(result[2].Excluded, "Examples: line must be greyed when every row is excluded.");
            Assert.IsTrue(result[3].Excluded);
            Assert.IsTrue(result[4].Excluded);
        }

        [Test]
        public void Annotate_OutlineMixedRows_NotGreyed_SuffixOnExamplesLine()
        {
            PickleTagFilter.Expression = "@keep";
            var step = new PickleStep("Given", "step <n>", table: null, docString: null);
            var rows = new IReadOnlyDictionary<string, string>[]
            {
                new Dictionary<string, string> { ["n"] = "1" },
                new Dictionary<string, string> { ["n"] = "2" }
            };
            var rowTags = new IReadOnlyList<string>[] { new[] { "@keep" }, new[] { "@drop" } };
            var examples = new PickleExamples(new[] { "n" }, rows, rowTags);
            var scenario = new PickleScenario("Z", new[] { step }, Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Scenario Outline: Z", "  Given step <n>", "  Examples:", "    | n |", "    | 1 |", "    | 2 |" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.AreEqual("(1 of 2 rows excluded by filter)", result[2].Suffix);
        }

        [Test]
        public void Annotate_MultipleExamplesBlocks_CombinedTotalOnFirstExamplesLineOnly()
        {
            PickleTagFilter.Expression = "@keep";
            var step = new PickleStep("Given", "step <n>", table: null, docString: null);
            var rows = new IReadOnlyDictionary<string, string>[]
            {
                new Dictionary<string, string> { ["n"] = "1" },
                new Dictionary<string, string> { ["n"] = "2" }
            };
            var rowTags = new IReadOnlyList<string>[] { new[] { "@keep" }, new[] { "@drop" } };
            var examples = new PickleExamples(new[] { "n" }, rows, rowTags);
            var scenario = new PickleScenario("Z", new[] { step }, Array.Empty<string>(), examples);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[]
            {
                "Scenario Outline: Z", "  Given step <n>",
                "  Examples:", "    | n |", "    | 1 |",
                "  Examples:", "    | n |", "    | 2 |"
            };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.AreEqual("(1 of 2 rows excluded by filter)", result[2].Suffix);
            Assert.IsNull(result[5].Suffix, "Second Examples: line must not repeat the suffix.");
        }

        [Test]
        public void Annotate_MultipleScenarios_EachExcludedIndependently()
        {
            PickleTagFilter.Expression = "@keep";
            var kept = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@keep" }, examples: null);
            var dropped = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { kept, dropped });
            var lines = new[] { "Scenario: A", "Scenario: B" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsFalse(result[0].Excluded);
            Assert.IsTrue(result[1].Excluded);
        }

        [Test]
        public void Annotate_TagLinesAboveScenario_TakeTheirOwnScenariosExcludedState()
        {
            // Regression: a tag line directly above a Scenario: line was previously given the PRECEDING
            // scenario's excluded state (the block hadn't started yet when that line was visited), so an
            // excluded scenario's own tag stayed bright and an included scenario's tag was wrongly dimmed.
            PickleTagFilter.Expression = "@keep";
            var dropped = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var kept = new PickleScenario("B", Array.Empty<PickleStep>(), new[] { "@keep" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { dropped, kept });
            var lines = new[] { "@drop", "Scenario: A", "", "@keep", "Scenario: B" };
            var result = ScenarioFilterAnnotator.Annotate(lines, feature);
            Assert.IsTrue(result[0].Excluded, "@drop tag line must be excluded together with its own scenario A.");
            Assert.IsTrue(result[1].Excluded);
            Assert.IsFalse(result[3].Excluded, "@keep tag line must not inherit scenario A's excluded state.");
            Assert.IsFalse(result[4].Excluded);
        }

        [Test]
        public void Annotate_MoreScenarioKeywordLinesThanParsedScenarios_DoesNotThrow_StopsAnnotatingPastThem()
        {
            // Regression: the accepted textual-boundary limitation (a doc string whose content starts a line
            // with literal "Scenario:") must degrade to "no further marking", never an IndexOutOfRangeException
            // that escapes the window's catch(PickleParseException) and leaves the preview pane empty.
            PickleTagFilter.Expression = "@keep";
            var scenario = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var lines = new[] { "Scenario: A", "Scenario: not a real scenario" };

            IReadOnlyList<ScenarioLineAnnotation> result = null;
            Assert.DoesNotThrow(() => result = ScenarioFilterAnnotator.Annotate(lines, feature));

            Assert.IsTrue(result[0].Excluded);
            Assert.IsFalse(result[1].Excluded);
        }

        [Test]
        public void Annotate_ExampleKeyword_RecognizedAsScenarioSynonym()
        {
            // "Example:" is Cucumber's default-English-dialect synonym for "Scenario:".
            PickleTagFilter.Expression = "@keep";
            var scenario = new PickleScenario("A", Array.Empty<PickleStep>(), new[] { "@drop" }, examples: null);
            var feature = new PickleFeature("X", Array.Empty<PickleStep>(), new[] { scenario });
            var result = ScenarioFilterAnnotator.Annotate(new[] { "Example: A" }, feature);
            Assert.IsTrue(result[0].Excluded);
        }
    }
}
