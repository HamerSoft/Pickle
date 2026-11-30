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
        // Default-English-dialect synonyms only (Cucumber's gherkin-languages.json "en" entry) - not a full
        // dialect-provider lookup. Deliberately bounded: see the ruling in this plan's ledger for why reading
        // every language's keywords is out of proportion to this card.
        private const string ScenarioOutlineKeyword = "Scenario Outline:";
        private const string ScenarioTemplateKeyword = "Scenario Template:";
        private const string ScenarioKeyword = "Scenario:";
        private const string ExampleKeyword = "Example:";
        private const string ExamplesKeyword = "Examples:";
        private const string ScenariosKeyword = "Scenarios:";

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

                if (IsScenarioKeywordLine(trimmed))
                {
                    scenarioIndex++;
                    if (scenarioIndex < feature.Scenarios.Count)
                    {
                        var scenario = feature.Scenarios[scenarioIndex];
                        var cases = ScenarioStepListBuilder.Build(feature, scenario);
                        var matchFlags = cases.Select(c => PickleTagFilter.Matches(c.Tags)).ToList();
                        currentExcluded = matchFlags.Count > 0 && matchFlags.All(m => !m);
                        var excludedCount = matchFlags.Count(m => !m);
                        pendingSuffix = !currentExcluded && scenario.Examples != null && excludedCount > 0
                            ? $"({excludedCount} of {matchFlags.Count} rows excluded by filter)"
                            : null;
                    }
                    else
                    {
                        // More scenario-keyword-shaped lines than the parser actually produced scenarios for
                        // (the accepted textual-boundary limitation: e.g. a doc string whose own content starts
                        // a line with literal "Scenario:"). Degrade to "stop annotating", never index out of
                        // bounds - a crash would be strictly worse than the already-accepted mis-marking.
                        currentExcluded = false;
                        pendingSuffix = null;
                    }

                    suffixPlaced = false;

                    // A scenario's tags sit on the line(s) directly above its Scenario:/Example: keyword line,
                    // and were visited before this block started, so they were stamped with the PRECEDING
                    // block's state (or the pre-scenario default). Re-stamp that contiguous run of tag lines
                    // with this block's actual state now that it's known.
                    for (var j = i - 1; j >= 0 && lines[j].TrimStart().StartsWith("@"); j--)
                    {
                        annotations[j] = new ScenarioLineAnnotation(currentExcluded, annotations[j].Suffix);
                    }
                }

                string suffixForThisLine = null;
                if (pendingSuffix != null && !suffixPlaced && IsExamplesKeywordLine(trimmed))
                {
                    suffixForThisLine = pendingSuffix;
                    suffixPlaced = true;
                }

                annotations[i] = new ScenarioLineAnnotation(currentExcluded, suffixForThisLine);
            }

            return annotations;
        }

        private static bool IsScenarioKeywordLine(string trimmed) =>
            trimmed.StartsWith(ScenarioOutlineKeyword) || trimmed.StartsWith(ScenarioTemplateKeyword) ||
            trimmed.StartsWith(ScenarioKeyword) || trimmed.StartsWith(ExampleKeyword);

        private static bool IsExamplesKeywordLine(string trimmed) =>
            trimmed.StartsWith(ExamplesKeyword) || trimmed.StartsWith(ScenariosKeyword);
    }
}
