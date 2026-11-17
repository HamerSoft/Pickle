using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Parsing
{
    public class StepPatternCompilerTests
    {
        [Test]
        public void Compile_RawRegex_WhenPatternStartsWithCaret()
        {
            var regex = StepPatternCompiler.Compile(@"^the player has (\d+) gold$");
            Assert.IsTrue(regex.IsMatch("the player has 42 gold"));
        }

        [Test]
        public void Compile_CucumberExpression_WithTypedPlaceholders()
        {
            var regex = StepPatternCompiler.Compile("the player has {int} gold");
            var match = regex.Match("the player has 42 gold");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("42", match.Groups[1].Value);
        }

        [Test]
        public void Compile_RawRegex_WhenPatternOnlyEndsWithDollar()
        {
            var regex = StepPatternCompiler.Compile(@"the player has (\d+) gold$");
            var match = regex.Match("the player has 42 gold");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("42", match.Groups[1].Value);
        }

        [Test]
        public void Compile_RawRegex_ForTheSpecsOwnUnanchoredExample()
        {
            // The design spec's own example: no ^ or $, but (\d+) is regex-only syntax.
            var regex = StepPatternCompiler.Compile(@"the player has (\d+) gold");
            Assert.AreEqual("7", regex.Match("the player has 7 gold").Groups[1].Value);
            Assert.IsFalse(regex.IsMatch("then the player has 7 gold coins"), "a raw regex must match the whole step text");
        }

        [Test]
        public void Compile_RawRegex_IsAnchoredAtBothEnds()
        {
            var regex = StepPatternCompiler.Compile(@"^the player has (\d+) gold");
            Assert.IsFalse(regex.IsMatch("the player has 7 gold coins"));
        }

        [Test]
        public void Compile_CucumberExpression_WithOptionalText_IsStillACucumberExpression()
        {
            var regex = StepPatternCompiler.Compile("I have {int} cucumber(s)");
            Assert.IsTrue(regex.IsMatch("I have 1 cucumber"));
            Assert.IsTrue(regex.IsMatch("I have 3 cucumbers"));
        }

        [Test]
        public void Compile_CucumberExpression_EvenWhenItEndsWithALiteralDollarSign()
        {
            // "$" here is a price, not a regex end-anchor - the {int} placeholder must still expand.
            var regex = StepPatternCompiler.Compile("the price is {int}$");
            var match = regex.Match("the price is 5$");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("5", match.Groups[1].Value);
        }

        [Test]
        public void Compile_CucumberExpression_EvenWhenItStartsWithALiteralCaret()
        {
            var regex = StepPatternCompiler.Compile("^{int} is the price");
            var match = regex.Match("^5 is the price");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("5", match.Groups[1].Value);
        }

        [Test]
        public void Registry_MarksWordAsNotUseableForSnippets_ButKeepsTheOtherThreeTypesUseable()
        {
            Assert.IsFalse(StepPatternCompiler.Registry.LookupByTypeName("word").UseForSnippets);
            Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("int").UseForSnippets);
            Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("float").UseForSnippets);
            Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("string").UseForSnippets);
        }
    }
}
