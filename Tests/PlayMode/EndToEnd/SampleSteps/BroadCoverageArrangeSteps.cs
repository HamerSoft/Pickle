using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd.SampleSteps
{
    /// <summary>
    /// Given/When steps for <c>BroadCoverage.feature</c>. Resolves the same <see cref="BroadCoverageContext"/>
    /// instance that <see cref="BroadCoverageAssertSteps"/> resolves, proving cross-class DI.
    /// </summary>
    public class BroadCoverageArrangeSteps
    {
        readonly BroadCoverageContext m_Context;
        public BroadCoverageArrangeSteps(BroadCoverageContext context) => m_Context = context;

        [Given("the broad-coverage context is reset")]
        public void ResetContext()
        {
            m_Context.Primed = false;
            m_Context.EventuallyAttempts = 0;
            m_Context.BackgroundRan = true;
        }

        [Given("the quest log contains:")]
        public void GivenTheQuestLogContains(PickleDataTable table) => m_Context.InventoryRows = table.Rows;

        [Given("the quest briefing is:")]
        public void GivenTheQuestBriefingIs(string docString) => m_Context.Briefing = docString;

        [When("the quest is primed")]
        public void WhenTheQuestIsPrimed() => m_Context.Primed = true;
    }
}
