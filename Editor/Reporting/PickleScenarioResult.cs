using System.Collections.Generic;
using System.Linq;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>The recorded outcome of running one scenario: its feature, its test name, and every step's result.</summary>
    public class PickleScenarioResult
    {
        /// <summary>The feature this scenario belongs to.</summary>
        public string FeatureName { get; set; }

        /// <summary>The stable test name generated for this scenario (see <c>ScenarioStepListBuilder</c>).</summary>
        public string ScenarioTestName { get; set; }

        /// <summary>The result of every step run for this scenario, in order.</summary>
        public List<PickleStepResult> Steps { get; set; }

        /// <summary>Every attachment recorded by an <c>[AfterScenario]</c>/<c>[BeforeScenario]</c> hook's own
        /// <c>IScenarioContext.Attach()</c> calls, in order. Distinct from any step's own <see cref="PickleStepResult.Attachments"/>.</summary>
        public List<PickleAttachment> Attachments { get; set; } = new();

        /// <summary>Whether every recorded step passed. A scenario with no steps is considered passed.</summary>
        public bool Passed => Steps != null && Steps.All(s => s.Passed);
    }
}
