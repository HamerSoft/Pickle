using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd.SampleSteps
{
    /// <summary>
    /// Then steps for <c>BroadCoverage.feature</c>. Resolves the same <see cref="BroadCoverageContext"/>
    /// instance that <see cref="BroadCoverageArrangeSteps"/> resolves, proving cross-class DI.
    /// </summary>
    public class BroadCoverageAssertSteps
    {
        readonly BroadCoverageContext m_Context;
        public BroadCoverageAssertSteps(BroadCoverageContext context) => m_Context = context;

        [Then("the broad-coverage background has run")]
        public void TheBackgroundHasRun() => Assert.IsTrue(m_Context.BackgroundRan);

        /// <summary>
        /// The inner step <c>Eventually</c> retries once per frame: fails on attempts 1-2, passes on
        /// attempt 3, well inside the feature's declared "within 3 seconds".
        /// </summary>
        [Then("the quest is marked complete")]
        public void TheQuestIsMarkedComplete()
        {
            m_Context.EventuallyAttempts++;
            Assert.IsTrue(m_Context.Primed && m_Context.EventuallyAttempts >= 3,
                $"attempt {m_Context.EventuallyAttempts}");
        }

        [Then("the quest log has {int} entries")]
        public void TheQuestLogHasEntries(int count) => Assert.AreEqual(count, m_Context.InventoryRows.Count - 1);

        [Then("the quest briefing mentions {string}")]
        public void TheQuestBriefingMentions(string word) => Assert.IsTrue(m_Context.Briefing.Contains(word));

        [Then("the recorded test tags include {string} and {string}")]
        public void TheRecordedTestTagsInclude(string first, string second)
        {
            var categories = TestContext.CurrentContext.Test.Properties[PropertyNames.Category];
            Assert.IsTrue(categories.Contains(first), $"expected category \"{first}\"");
            Assert.IsTrue(categories.Contains(second), $"expected category \"{second}\"");
        }

        /// <summary>
        /// Deliberately order-independent: hooks run for every scenario in the assembly (not just
        /// this feature's), so an exact count would only pass by coincidence of file/scenario order.
        /// What always holds, regardless of order: by the time this scenario's own before-hook has
        /// run, at least one before-hook has run; and no scenario has finished (after-hook included)
        /// without having started (before-hook included) first - including this one, mid-run.
        /// </summary>
        [Then("the broad-coverage before-hook has run at least once")]
        public void BeforeHookRanAtLeastOnce() => Assert.GreaterOrEqual(BroadCoverageHookLog.BeforeScenarioCount, 1);

        [Then("the broad-coverage after-hook has run exactly one fewer time than the before-hook")]
        public void AfterHookRanOneFewerTimeThanBefore() =>
            Assert.AreEqual(BroadCoverageHookLog.BeforeScenarioCount - 1, BroadCoverageHookLog.AfterScenarioCount);
    }
}
