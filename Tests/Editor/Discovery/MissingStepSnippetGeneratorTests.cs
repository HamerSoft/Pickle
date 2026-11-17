using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class MissingStepSnippetGeneratorTests
    {
        [Test]
        public void Generate_TypesIntAndFloatPlaceholders_AndNamesTheMethodFromTheLiteralWords()
        {
            var result = MissingStepSnippetGenerator.Generate("Then",
                "the sphere rotates to 45 degrees over 1.5 seconds");

            StringAssert.Contains(
                "[Then(\"the sphere rotates to {int} degrees over {float} seconds\")]", result);
            StringAssert.Contains(
                "public void ThenTheSphereRotatesToDegreesOverSeconds(int int1, double float1)", result);
        }

        [Test]
        public void Generate_TypesAQuotedToken_AsString()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "the player is named \"Bob\"");

            StringAssert.Contains("[Given(\"the player is named {string}\")]", result);
            StringAssert.Contains("public void GivenThePlayerIsNamed(string string1)", result);
        }

        [Test]
        public void Generate_ProducesAZeroParameterStub_ForStepTextWithNoPlaceholders()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "a sphere is in the scene");

            StringAssert.Contains("[Given(\"a sphere is in the scene\")]", result);
            StringAssert.Contains("public void GivenASphereIsInTheScene()", result);
        }

        [Test]
        public void Generate_FallsBackToKeywordPlusStep_WhenTheWholeTextIsOnePlaceholder()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "42");

            StringAssert.Contains("[Given(\"{int}\")]", result);
            StringAssert.Contains("public void GivenStep(int int1)", result);
        }

        [Test]
        public void Generate_PrefersIntOverFloat_ForEveryAmbiguousNumericToken()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "the player has 5 gold and 3 gems");

            StringAssert.Contains("[Given(\"the player has {int} gold and {int} gems\")]", result);
            StringAssert.Contains(
                "public void GivenThePlayerHasGoldAndGems(int int1, int int2)", result);
        }

        [Test]
        public void Generate_IncludesAThrowingBody()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "a sphere is in the scene");

            StringAssert.Contains("throw new NotImplementedException();", result);
        }

        [Test]
        public void Generate_EscapesParenthesesSoThePastedAttributeCompiles()
        {
            // The vendored generator escapes literal "(" as "\(" (optional-text syntax) - that backslash must
            // be doubled to be a valid C# string literal, or the pasted attribute fails with CS1009.
            var result = MissingStepSnippetGenerator.Generate("Given", "the player (Bob) waits");

            StringAssert.Contains("[Given(\"the player \\\\(Bob) waits\")]", result);
        }

        [Test]
        public void Generate_EscapesForwardSlashesSoThePastedAttributeCompiles()
        {
            // The vendored generator escapes literal "/" as "\/" (alternation syntax) - same C# escaping need.
            var result = MissingStepSnippetGenerator.Generate("Given", "a/b split");

            StringAssert.Contains("[Given(\"a\\\\/b split\")]", result);
        }
    }
}
