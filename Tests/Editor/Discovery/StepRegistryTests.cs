using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class FakeSteps
    {
        [Given(@"^the player has (\d+) gold$")]
        public void GivenGold(int amount) { }

        [When(@"^the player walks (\d+) steps$")]
        public void WhenWalks(int steps) { }
    }

    class DuplicateFakeSteps
    {
        [Given(@"^the player has (\d+) gold$")]
        public void AlsoGivenGold(int amount) { }
    }

    public class StepRegistryTests
    {
        [Test]
        public void Match_FindsBindingByPattern()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(FakeSteps).Assembly);
            // Uses a step only FakeSteps declares: DuplicateFakeSteps lives in this same
            // test assembly, so the shared "gold" step would be ambiguous here.
            var binding = registry.Match("the player walks 3 steps");
            Assert.AreEqual(typeof(FakeSteps), binding.DeclaringType);
        }

        [Test]
        public void Match_ThrowsPickleMissingStepException_WhenNothingMatches()
        {
            var registry = new StepRegistry();
            Assert.Throws<PickleMissingStepException>(() => registry.Match("nothing registered for this"));
        }

        [Test]
        public void Match_ThrowsPickleAmbiguousStepException_WhenTwoBindingsMatch()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(FakeSteps).Assembly);
            registry.ScanAssembly(typeof(DuplicateFakeSteps).Assembly);
            Assert.Throws<PickleAmbiguousStepException>(() => registry.Match("the player has 5 gold"));
        }
    }
}
