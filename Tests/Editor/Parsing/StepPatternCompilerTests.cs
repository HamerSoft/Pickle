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
    }
}
