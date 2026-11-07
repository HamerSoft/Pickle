using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>
    /// A process-wide buffer of <see cref="PickleScenarioResult"/>s. Scenarios record their outcome here as
    /// they run; something that writes a report (see <see cref="PrettyReportCallbacks"/>) drains it afterwards.
    /// </summary>
    public static class ReportAccumulator
    {
        private static readonly List<PickleScenarioResult> Results = new List<PickleScenarioResult>();

        /// <summary>Records a scenario's result.</summary>
        public static void Record(PickleScenarioResult result)
        {
            Results.Add(result);
        }

        /// <summary>Returns every result recorded so far, and clears the internal buffer.</summary>
        public static IReadOnlyList<PickleScenarioResult> Drain()
        {
            var drained = new List<PickleScenarioResult>(Results);
            Results.Clear();
            return drained;
        }
    }
}
