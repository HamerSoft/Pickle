using System;
using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    [TestFixture]
    public class ScenarioStepListBuilderTests
    {
        [Test]
        public void Build_PrependsBackgroundSteps()
        {
            var feature = new PickleFeature("Feature", new[] { Step("the game has started") }, new[] { PlainScenario });
            var cases = ScenarioStepListBuilder.Build(feature, PlainScenario);
            Assert.AreEqual("the game has started", cases[0].Steps[0].Text);
        }

        [Test]
        public void Build_NeverSubstitutesPlaceholders_IntoFeatureLevelBackgroundSteps()
        {
            var feature = new PickleFeature("F", new[] { Step("the board shows <amount>") }, Array.Empty<PickleScenario>());
            var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" }, rows: new[] { Row("5") });

            var cases = ScenarioStepListBuilder.Build(feature, scenario);

            Assert.AreEqual("the board shows <amount>", cases[0].Steps[0].Text, "the Background step must stay literal");
            Assert.AreEqual("the player has 5 gold", cases[0].Steps[1].Text, "the outline's own step must still substitute");
        }

        [Test]
        public void Build_NeverSubstitutesPlaceholders_IntoRuleLevelBackgroundSteps()
        {
            var ruleBackgroundStep = Step("the board shows <amount>");
            var ownStep = Step("the player has <amount> gold");
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { ruleBackgroundStep, ownStep },
                Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows), ruleBackgroundStepCount: 1);

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("the board shows <amount>", cases[0].Steps[0].Text, "the Rule Background step must stay literal");
            Assert.AreEqual("the player has 5 gold", cases[0].Steps[1].Text, "the outline's own step must still substitute");
        }

        [Test]
        public void Build_NeverSubstitutesPlaceholders_IntoEitherFeatureOrRuleLevelBackgroundSteps_WhenBothArePresent()
        {
            var feature = new PickleFeature("F", new[] { Step("feature bg shows <amount>") }, Array.Empty<PickleScenario>());
            var ruleBackgroundStep = Step("rule bg shows <amount>");
            var ownStep = Step("the player has <amount> gold");
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { ruleBackgroundStep, ownStep },
                Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows), ruleBackgroundStepCount: 1);

            var cases = ScenarioStepListBuilder.Build(feature, scenario);

            Assert.AreEqual("feature bg shows <amount>", cases[0].Steps[0].Text);
            Assert.AreEqual("rule bg shows <amount>", cases[0].Steps[1].Text);
            Assert.AreEqual("the player has 5 gold", cases[0].Steps[2].Text);
        }

        [Test]
        public void Build_OneCasePerExamplesRow_WithSubstitutedPlaceholders()
        {
            var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" },
                rows: new[] { Row("5"), Row("10") });
            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
            Assert.AreEqual(2, cases.Count);
            Assert.AreEqual("the player has 5 gold", cases[0].Steps[0].Text);
            Assert.AreEqual("the player has 10 gold", cases[1].Steps[0].Text);
        }

        [Test]
        public void Build_NamesTestsFromScenarioTitleAndRowValues()
        {
            var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" }, rows: new[] { Row("5") });
            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
            Assert.AreEqual("Gold pickup (amount: 5)", cases[0].TestName);
        }

        [Test]
        public void Build_DisambiguatesIdenticalRows_WithANumericSuffix()
        {
            var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" },
                rows: new[] { Row("5"), Row("5") });
            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
            Assert.AreNotEqual(cases[0].TestName, cases[1].TestName);
        }

        [Test]
        public void Build_LeavesAnUnmatchedPlaceholder_AsLiteralText()
        {
            var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "other" }, rows: new[] { Row("5") });
            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
            Assert.AreEqual("the player has <amount> gold", cases[0].Steps[0].Text);
        }

        [Test]
        public void Build_SubstitutesPlaceholders_IntoDataTableCells()
        {
            var step = new PickleStep("Given", "the wallet contains", new PickleDataTable(new[] { (IReadOnlyList<string>)new[] { "gold", "<amount>" } }), null);
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows));

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("5", cases[0].Steps[0].Table.Rows[0][1]);
        }

        [Test]
        public void Build_SubstitutesPlaceholders_IntoDocStrings()
        {
            var step = new PickleStep("Given", "the payload is", null, "{\"amount\": <amount>}");
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows));

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("{\"amount\": 5}", cases[0].Steps[0].DocString);
        }

        [Test]
        public void Build_SubstitutesDocStringContent_ButNeverTheMediaType()
        {
            var step = new PickleStep("Given", "the payload is", null, "{\"amount\": <amount>}", "json");
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["amount"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "amount" }, rows));

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("{\"amount\": 5}", cases[0].Steps[0].DocString);
            Assert.AreEqual("json", cases[0].Steps[0].DocStringMediaType);
        }

        [Test]
        public void Build_LeavesAnUnmatchedPlaceholder_AsLiteralText_InADataTableCell()
        {
            var step = new PickleStep("Given", "the wallet contains", new PickleDataTable(new[] { (IReadOnlyList<string>)new[] { "gold", "<amount>" } }), null);
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["other"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "other" }, rows));

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("<amount>", cases[0].Steps[0].Table.Rows[0][1]);
        }

        [Test]
        public void Build_LeavesAnUnmatchedPlaceholder_AsLiteralText_InADocString()
        {
            var step = new PickleStep("Given", "the payload is", null, "{\"amount\": <amount>}");
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["other"] = "5" } };
            var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(), new PickleExamples(new[] { "other" }, rows));

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("{\"amount\": <amount>}", cases[0].Steps[0].DocString);
        }

        [Test]
        public void Build_LeavesAnUnmatchedPlaceholder_AsLiteralText_InTheScenarioOutlinesOwnTitle()
        {
            var scenario = OutlineScenario("the player has gold", columns: new[] { "n" }, rows: new[] { Row("3") });
            scenario = new PickleScenario("Eat <typo> coins", scenario.Steps, scenario.Tags, scenario.Examples);

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("Eat <typo> coins (n: 3)", cases[0].TestName);
        }

        [Test]
        public void Build_SubstitutesEachRow_FromItsOwnExamplesBlock_NotAMergedDictionary()
        {
            // Two Examples blocks with different headers, flattened into one PickleExamples the way
            // GherkinDocumentLoader.MapExamples does: Columns is the union of both blocks' headers, but each
            // row's dictionary only holds its own block's column.
            var step = new PickleStep("Given", "the payload is", null, "{\"a\": <a>, \"b\": <b>}");
            var rows = new List<IReadOnlyDictionary<string, string>>
            {
                new Dictionary<string, string> { ["a"] = "1" },
                new Dictionary<string, string> { ["b"] = "2" }
            };
            var scenario = new PickleScenario("Gold pickup", new[] { step }, Array.Empty<string>(),
                new PickleExamples(new[] { "a", "b" }, rows));

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("{\"a\": 1, \"b\": <b>}", cases[0].Steps[0].DocString, "row 0 only has column 'a'");
            Assert.AreEqual("{\"a\": <a>, \"b\": 2}", cases[1].Steps[0].DocString, "row 1 only has column 'b'");
        }

        [Test]
        public void Build_ResolvesAndToThePrecedingConcreteKeyword()
        {
            var scenario = new PickleScenario("S", new[]
            {
                Step("Given", "a"), Step("And", "b"), Step("When", "c"), Step("And", "d")
            }, Array.Empty<string>(), null);

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual(new[] { "Given", "Given", "When", "When" },
                cases[0].Steps.Select(s => s.Keyword).ToArray());
        }

        [Test]
        public void Build_ResolvesAScenarioSStepAcrossTheBackgroundBoundary()
        {
            var feature = new PickleFeature("F", new[] { Step("Given", "bg step") }, new[] { PlainScenario });
            var scenario = new PickleScenario("S", new[] { Step("And", "continues background") },
                Array.Empty<string>(), null);

            var cases = ScenarioStepListBuilder.Build(feature, scenario);

            Assert.AreEqual("Given", cases[0].Steps[1].Keyword);
        }

        [Test]
        public void Build_DefaultsToGiven_WhenTheVeryFirstStepIsItselfAContinuationKeyword()
        {
            var scenario = new PickleScenario("S", new[] { Step("And", "weird leading and") },
                Array.Empty<string>(), null);

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("Given", cases[0].Steps[0].Keyword);
        }

        [Test]
        public void Build_SubstitutesPlaceholders_IntoTheScenarioOutlinesOwnTitle()
        {
            var scenario = OutlineScenario("the player has gold", columns: new[] { "n" }, rows: new[] { Row("3") });
            scenario = new PickleScenario("Eat <n> coins", scenario.Steps, scenario.Tags, scenario.Examples);

            var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

            Assert.AreEqual("Eat 3 coins (n: 3)", cases[0].TestName);
        }

        [Test]
        public void Build_NonOutlineCase_TagsAreTheFeatureAndScenarioUnion_Stripped()
        {
            var feature = new PickleFeature("F", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>(), new[] { "@slow" });
            var scenario = new PickleScenario("S", new[] { Step("x") }, new[] { "@smoke" }, null);

            var cases = ScenarioStepListBuilder.Build(feature, scenario);

            CollectionAssert.AreEquivalent(new[] { "slow", "smoke" }, cases[0].Tags);
        }

        [Test]
        public void Build_OutlineRow_TagsAreFeatureScenarioAndRowUnion_Stripped()
        {
            var feature = new PickleFeature("F", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>(), new[] { "@slow" });
            var rows = new List<IReadOnlyDictionary<string, string>> { new Dictionary<string, string> { ["v"] = "1" } };
            var examples = new PickleExamples(new[] { "v" }, rows, new[] { (IReadOnlyList<string>)new[] { "@second" } });
            var scenario = new PickleScenario("O", new[] { Step("x") }, new[] { "@smoke" }, examples);

            var cases = ScenarioStepListBuilder.Build(feature, scenario);

            CollectionAssert.AreEquivalent(new[] { "slow", "smoke", "second" }, cases[0].Tags);
        }

        [Test]
        public void StripTagPrefix_RemovesOneLeadingAt_ButLeavesAnUnprefixedTagUnchanged()
        {
            Assert.AreEqual("ui", ScenarioStepListBuilder.StripTagPrefix("@ui"));
            Assert.AreEqual("ui", ScenarioStepListBuilder.StripTagPrefix("ui"));
        }

        static PickleStep Step(string text) => new PickleStep("Given", text, null, null);
        static PickleStep Step(string keyword, string text) => new PickleStep(keyword, text, null, null);

        static PickleFeature EmptyFeature => new PickleFeature("Feature", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>());

        static PickleScenario PlainScenario => new PickleScenario("Plain scenario", new[] { Step("something happens") }, Array.Empty<string>(), null);

        static string[] Row(params string[] values) => values;

        static PickleScenario OutlineScenario(string stepText, string[] columns, string[][] rows)
        {
            var exampleRows = rows.Select(row => (IReadOnlyDictionary<string, string>)columns
                .Zip(row, (col, val) => new KeyValuePair<string, string>(col, val))
                .ToDictionary(kv => kv.Key, kv => kv.Value)).ToList();
            return new PickleScenario("Gold pickup", new[] { Step(stepText) }, Array.Empty<string>(), new PickleExamples(columns, exampleRows));
        }
    }
}
