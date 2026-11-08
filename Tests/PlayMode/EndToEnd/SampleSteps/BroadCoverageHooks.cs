using HamerSoft.Pickle.Editor.Execution;

namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd.SampleSteps
{
    /// <summary>Before/after-scenario hooks for <c>BroadCoverage.feature</c>, recording each run to <see cref="BroadCoverageHookLog"/>.</summary>
    public class BroadCoverageHooks
    {
        [BeforeScenario]
        public void Before() => BroadCoverageHookLog.BeforeScenarioCount++;

        [AfterScenario]
        public void After() => BroadCoverageHookLog.AfterScenarioCount++;
    }
}
