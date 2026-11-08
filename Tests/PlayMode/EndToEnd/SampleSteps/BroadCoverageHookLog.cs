namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd.SampleSteps
{
    /// <summary>
    /// Process-wide record of how many times <see cref="BroadCoverageHooks"/> has run, so the second
    /// scenario in <c>BroadCoverage.feature</c> can prove hook ordering across a scenario boundary.
    /// </summary>
    public static class BroadCoverageHookLog
    {
        public static int BeforeScenarioCount;
        public static int AfterScenarioCount;
    }
}
