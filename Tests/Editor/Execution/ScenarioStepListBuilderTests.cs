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
        public void Build_ThrowsPickleOutlinePlaceholderException_WhenRowMissingAReferencedColumn()
        {
            var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "other" }, rows: new[] { Row("5") });
            Assert.Throws<PickleOutlinePlaceholderException>(() => ScenarioStepListBuilder.Build(EmptyFeature, scenario));
        }

        static PickleStep Step(string text) => new PickleStep("Given", text, null, null);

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
