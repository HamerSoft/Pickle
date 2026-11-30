using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>Whether one preview line belongs to a scenario the active <see cref="PickleTagFilter"/> would exclude.</summary>
    internal readonly struct ScenarioLineAnnotation
    {
        internal bool Excluded { get; }
        internal string Suffix { get; }

        internal ScenarioLineAnnotation(bool excluded, string suffix = null)
        {
            Excluded = excluded;
            Suffix = suffix;
        }
    }

    /// <summary>
    /// Correlates a feature file's raw preview lines with its parsed <see cref="PickleScenario"/>s to mark, per
    /// line, whether the active <see cref="PickleTagFilter"/> would exclude the scenario it belongs to - reusing
    /// the exact pipeline <see cref="HamerSoft.Pickle.Editor.Execution.GherkinSuiteAttribute"/> itself uses
    /// (<see cref="ScenarioStepListBuilder.Build"/> then <see cref="PickleTagFilter.Matches"/>), so this is never a
    /// second, divergent notion of "excluded". Boundary detection is textual (keyword-prefix matching on each
    /// trimmed line), not based on real source positions - <see cref="PickleDocumentModel"/> carries none - so a
    /// doc-string body that itself starts a line with literal text "Scenario:"/"Examples:" would be misread as a
    /// real boundary; accepted per the tag-filter-editor-ui design doc, out of proportion to fix for this card.
    /// </summary>
    internal static class ScenarioFilterAnnotator
    {
        private const string ScenarioOutlineKeyword = "Scenario Outline:";
        private const string ScenarioKeyword = "Scenario:";
        private const string ExamplesKeyword = "Examples:";

        internal static IReadOnlyList<ScenarioLineAnnotation> Annotate(IReadOnlyList<string> lines, PickleFeature feature)
        {
            var annotations = new ScenarioLineAnnotation[lines.Count];
            var scenarioIndex = -1;
            var currentExcluded = false;
            string pendingSuffix = null;
            var suffixPlaced = false;

            for (var i = 0; i < lines.Count; i++)
            {
                var trimmed = lines[i].TrimStart();

                if (trimmed.StartsWith(ScenarioOutlineKeyword) || trimmed.StartsWith(ScenarioKeyword))
                {
                    scenarioIndex++;
                    var scenario = feature.Scenarios[scenarioIndex];
                    var cases = ScenarioStepListBuilder.Build(feature, scenario);
                    var matchFlags = cases.Select(c => PickleTagFilter.Matches(c.Tags)).ToList();
                    currentExcluded = matchFlags.Count > 0 && matchFlags.All(m => !m);
                    var excludedCount = matchFlags.Count(m => !m);
                    pendingSuffix = !currentExcluded && scenario.Examples != null && excludedCount > 0
                        ? $"({excludedCount} of {matchFlags.Count} rows excluded by filter)"
                        : null;
                    suffixPlaced = false;
                }

                string suffixForThisLine = null;
                if (pendingSuffix != null && !suffixPlaced && trimmed.StartsWith(ExamplesKeyword))
                {
                    suffixForThisLine = pendingSuffix;
                    suffixPlaced = true;
                }

                annotations[i] = new ScenarioLineAnnotation(currentExcluded, suffixForThisLine);
            }

            return annotations;
        }
    }
}
