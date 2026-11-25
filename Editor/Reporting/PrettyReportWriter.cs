using System.Collections.Generic;
using System.IO;
using System.Text;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>Formats recorded scenario results as readable, human-facing text, and can write that text to disk.</summary>
    public static class PrettyReportWriter
    {
        private const string PASS_MARKER = "✔";
        private const string FAIL_MARKER = "✘";
        private const string SKIPPED_MARKER = "-";
        private const string UNDEFINED_MARKER = "?";

        /// <summary>Formats every scenario's feature name, test name, and per-step outcome as plain text - one
        /// marker per <see cref="PickleStepStatus"/>: ✔ passed, ✘ failed, - skipped, ? undefined.</summary>
        public static string Format(IReadOnlyList<PickleScenarioResult> results)
        {
            var builder = new StringBuilder();

            foreach (var scenario in results)
            {
                builder.Append("Feature: ").AppendLine(scenario.FeatureName);
                var scenarioMarker = scenario.Passed ? PASS_MARKER : FAIL_MARKER;
                builder.Append("  Scenario: ").Append(scenario.ScenarioTestName).Append(" ").AppendLine(scenarioMarker);

                if (scenario.Steps != null)
                {
                    foreach (var step in scenario.Steps)
                    {
                        var stepMarker = StepMarker(step.Status);
                        builder.Append("    ").Append(stepMarker).Append(" ").AppendLine(step.StepText);

                        if (!step.Passed && !string.IsNullOrEmpty(step.FailureMessage))
                        {
                            builder.Append("        ").AppendLine(step.FailureMessage);
                        }
                    }
                }

                builder.AppendLine();
            }

            return builder.ToString();
        }

        private static string StepMarker(PickleStepStatus status) => status switch
        {
            PickleStepStatus.Passed => PASS_MARKER,
            PickleStepStatus.Skipped => SKIPPED_MARKER,
            PickleStepStatus.Undefined => UNDEFINED_MARKER,
            _ => FAIL_MARKER,
        };

        /// <summary>Formats <paramref name="results"/> and writes the text to <paramref name="filePath"/>,
        /// creating the containing directory if needed and overwriting any existing file.</summary>
        public static void WriteToFile(IReadOnlyList<PickleScenarioResult> results, string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(filePath, Format(results));
        }
    }
}
