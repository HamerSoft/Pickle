using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class GherkinLineRendererTests
    {
        [Test]
        public void ToRichText_ColorsBlockKeyword_PreservesLeadingWhitespace()
        {
            var result = GherkinLineRenderer.ToRichText("  Scenario: Player picks up gold");
            Assert.AreEqual("  <color=#569CD6>Scenario:</color><noparse> Player picks up gold</noparse>", result);
        }

        [Test]
        public void ToRichText_ColorsStepKeyword()
        {
            var result = GherkinLineRenderer.ToRichText("    Given the player has 0 gold");
            Assert.AreEqual("    <color=#C586C0>Given</color><noparse> the player has 0 gold</noparse>", result);
        }

        [Test]
        public void ToRichText_NoKeyword_WrapsWholeLineInNoparse()
        {
            var result = GherkinLineRenderer.ToRichText("      | starting |");
            Assert.AreEqual("<noparse>      | starting |</noparse>", result);
        }

        [Test]
        public void ToRichText_PlaceholderAngleBrackets_SurviveInsideNoparse()
        {
            // the exact line from Tests/PlayMode/EndToEnd/SampleFeatures/GoldPickup.feature
            var result = GherkinLineRenderer.ToRichText("    Given the player has <starting> gold");
            Assert.AreEqual("    <color=#C586C0>Given</color><noparse> the player has <starting> gold</noparse>", result);
        }
    }
}
