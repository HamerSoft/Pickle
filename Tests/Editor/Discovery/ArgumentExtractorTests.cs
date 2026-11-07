using System.Reflection;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class QuotedFixtureSteps
    {
        [Given("the quoted-fixture name is {string}")] public void Name(string name) { }
        [Given("the quoted-fixture word is {word}")] public void Word(string word) { }
        [Given("the quoted-fixture speed is {float}")] public void Speed(double speed) { }
        [Given(@"^the quoted-fixture raw text is (.*)$")] public void Raw(string text) { }
    }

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
            public void GivenOptionalWord(string word) { }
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

        [TestCase("the quoted-fixture name is \"Bob\"", "Bob")]
        [TestCase("the quoted-fixture name is 'Bob'", "Bob")]
        [TestCase("the quoted-fixture name is \"\"", "")]
        [TestCase("the quoted-fixture name is \"say \\\"hi\\\"\"", "say \"hi\"")]
        public void Extract_StringParameter_IsPassedWithoutItsQuotes(string stepText, string expected)
        {
            var args = ExtractViaRegistry(stepText);
            Assert.AreEqual(expected, args[0]);
        }

        [Test]
        public void Extract_WordParameter_IsPassedAsIs()
        {
            Assert.AreEqual("banana", ExtractViaRegistry("the quoted-fixture word is banana")[0]);
        }

        [Test]
        public void Extract_FloatParameter_IsConvertedToDouble()
        {
            Assert.AreEqual(2.5d, ExtractViaRegistry("the quoted-fixture speed is 2.5")[0]);
        }

        [Test]
        public void Extract_RawRegexCapture_KeepsQuotesItMatched()
        {
            // Only a Cucumber {string} capture is unquoted; a raw regex capture is exactly what the regex matched.
            Assert.AreEqual("\"Bob\"", ExtractViaRegistry("the quoted-fixture raw text is \"Bob\"")[0]);
        }

        static object[] ExtractViaRegistry(string stepText)
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(QuotedFixtureSteps).Assembly);
            var step = new PickleStep("Given", stepText, null, null);
            return ArgumentExtractor.Extract(registry.Match(stepText), step);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_OnConversionFailure()
        {
            var binding = MakeBinding(@"the player has (.*) gold", nameof(FakeSteps.GivenGold));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has lots gold", null, null)));
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_WhenAnOptionalRawRegexGroupDoesNotParticipate()
        {
            // The optional "(try )?" group never fires for this step text - it must not silently become "".
            var binding = MakeBinding(@"^I (try )?open the door$", nameof(FakeSteps.GivenOptionalWord));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "I open the door", null, null)));
        }
    }
}
