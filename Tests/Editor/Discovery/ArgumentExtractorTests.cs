using System.Reflection;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class ArgumentExtractorTests
    {
        // Nested so it does not collide with FakeSteps in StepRegistryTests.cs (same namespace).
        class FakeSteps
        {
            public void GivenGold(int amount) { }
            public void GivenTable(string name, PickleDataTable table) { }
            public void GivenOneArg(int a) { }
            public void GivenDocString(string name, string docString) { }
            public void GivenNoArgs() { }
        }

        static StepBinding MakeBinding(string pattern, string methodName)
        {
            return new StepBinding(new Regex(pattern), typeof(FakeSteps).GetMethod(methodName));
        }

        [Test]
        public void Extract_ConvertsCapturedGroupToParameterType()
        {
            var binding = MakeBinding(@"the player has (\d+) gold", nameof(FakeSteps.GivenGold));
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has 7 gold", null, null));
            Assert.AreEqual(7, args[0]);
        }

        [Test]
        public void Extract_AppendsDataTable_WhenStepHasOneAndMethodExpectsOne()
        {
            var binding = MakeBinding(@"a shop named (.*)", nameof(FakeSteps.GivenTable));
            var table = new PickleDataTable(new[] { new[] { "item", "price" } });
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a shop named Bob's", table, null));
            Assert.AreSame(table, args[1]);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_OnCountMismatch()
        {
            var binding = MakeBinding(@"the player has (\d+) gold and (\d+) silver", nameof(FakeSteps.GivenOneArg));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has 1 gold and 2 silver", null, null)));
        }

        [Test]
        public void Extract_AppendsDocString_WhenStepHasOneAndMethodExpectsString()
        {
            var binding = MakeBinding(@"a note named (.*)", nameof(FakeSteps.GivenDocString));
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a note named memo", null, "line one\nline two"));
            Assert.AreEqual("line two", ((string)args[1]).Split('\n')[1]);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_WhenMethodExpectsTableButStepHasNone()
        {
            var binding = MakeBinding(@"a shop named (.*)", nameof(FakeSteps.GivenTable));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a shop named Bob's", null, null)));
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_OnConversionFailure()
        {
            var binding = MakeBinding(@"the player has (.*) gold", nameof(FakeSteps.GivenGold));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has lots gold", null, null)));
        }
    }
}
