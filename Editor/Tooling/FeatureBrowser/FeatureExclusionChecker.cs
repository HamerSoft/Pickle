using System.Linq;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Decides whether an entire feature file is excluded by the active <see cref="PickleTagFilter"/>: it has at
    /// least one scenario, and every scenario is itself fully excluded. Uses the same
    /// <see cref="ScenarioStepListBuilder.Build"/> then <see cref="PickleTagFilter.Matches"/> pipeline as
    /// <see cref="ScenarioFilterAnnotator"/>, so the two never disagree about what "excluded" means.
    /// </summary>
    internal static class FeatureExclusionChecker
    {
        internal static bool IsFullyExcluded(PickleFeature feature)
        {
            return feature.Scenarios.Count > 0 && feature.Scenarios.All(scenario => IsScenarioFullyExcluded(feature, scenario));
        }

        private static bool IsScenarioFullyExcluded(PickleFeature feature, PickleScenario scenario)
        {
            var cases = ScenarioStepListBuilder.Build(feature, scenario);
            return cases.Count > 0 && cases.All(c => !PickleTagFilter.Matches(c.Tags));
        }
    }
}
