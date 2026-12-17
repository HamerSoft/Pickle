using System.Collections;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.EndToEnd.SampleSteps
{
    /// <summary>
    /// Logic-only steps for the EditMode smoke feature. The yielded step proves an EditMode Gherkin
    /// scenario is pumped by Unity's test runner (the same [UnityTest]-shaped IEnumerator path Pickle uses
    /// for PlayMode) without any Pickle-owned editor coroutine pump.
    /// </summary>
    public class WalletSteps
    {
        // Instance field: ScenarioContainer creates a fresh instance per scenario run, so state never leaks
        // across scenarios.
        int _balance;

        [Given("the wallet is empty")]
        public void GivenTheWalletIsEmpty()
        {
            _balance = 0;
        }

        [When("{int} gold is added")]
        public IEnumerator WhenGoldIsAdded(int amount)
        {
            // Yield to prove the EditMode test runner pumps this IEnumerator-returning step.
            yield return null;
            _balance += amount;
        }

        [Then("the wallet contains {int} gold")]
        public void ThenTheWalletContains(int expected)
        {
            Assert.AreEqual(expected, _balance);
        }
    }
}
