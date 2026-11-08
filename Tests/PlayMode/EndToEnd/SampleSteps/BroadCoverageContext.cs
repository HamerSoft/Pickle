using System.Collections.Generic;

namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd.SampleSteps
{
    /// <summary>
    /// Scenario-scoped shared state for <c>BroadCoverage.feature</c>, resolved by constructor
    /// injection into both <see cref="BroadCoverageArrangeSteps"/> and <see cref="BroadCoverageAssertSteps"/>
    /// (cross-class DI through <c>ScenarioContainer</c>, same pattern as the Eventually fixture tests).
    /// </summary>
    public class BroadCoverageContext
    {
        public IReadOnlyList<IReadOnlyList<string>> InventoryRows;
        public string Briefing;
        public bool Primed;
        public int EventuallyAttempts;
        public bool BackgroundRan;
    }
}
