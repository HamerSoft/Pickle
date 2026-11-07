using System.Collections;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd.SampleSteps
{
    /// <summary>
    /// Step definitions for <c>GoldPickup.feature</c>. All three steps live on one class so that
    /// <see cref="ScenarioContainer"/>'s per-scenario resolve-and-cache behavior gives every step
    /// invocation within a single scenario run the same instance, letting <see cref="m_GoldCount"/>
    /// carry the starting gold value from <c>Given</c> to <c>Then</c>.
    /// </summary>
    public class GoldPickupSteps
    {
        // Instance field, NOT static: a Scenario Outline's rows each get a fresh ScenarioContainer
        // (and therefore a fresh instance of this class) per Task 5/12's design, so sharing state via
        // a static field would leak the gold count between the "starting: 0" and "starting: 5" rows.
        int m_GoldCount;

        [Given("the player has {int} gold")]
        public void GivenThePlayerHasGold(int startingGold)
        {
            m_GoldCount = startingGold;
        }

        [When("the player waits one frame")]
        public IEnumerator WhenThePlayerWaitsOneFrame()
        {
            // Only passes under a genuinely running Play Mode loop: a synchronous invocation would
            // never resume past this yield.
            yield return null;
        }

        [Then("the player's gold count is {int}")]
        public void ThenThePlayersGoldCountIs(int expectedGold)
        {
            Assert.AreEqual(expectedGold, m_GoldCount);
        }
    }
}
