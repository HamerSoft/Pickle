using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>Thrown when a Scenario Outline step references a &lt;column&gt; that is not in the Examples row.</summary>
    public class PickleOutlinePlaceholderException : Exception
    {
        public string Column { get; }

        public PickleOutlinePlaceholderException(string column)
            : base("Scenario Outline step references <" + column + "> but the Examples table has no such column.")
        {
            Column = column;
        }
    }

    /// <summary>One concrete, runnable case of a scenario: a display name plus its fully resolved step list.</summary>
    public class PickleScenarioCase
    {
        public string TestName { get; }
        public IReadOnlyList<PickleStep> Steps { get; }

        /// <summary>
        /// Every tag this case carries: the feature's, the scenario's, and (for an outline row) that row's
        /// Examples-block tags. Each is stripped of a leading <c>@</c> and deduplicated.
        /// </summary>
        public IReadOnlyList<string> Tags { get; }

        public PickleScenarioCase(string testName, IReadOnlyList<PickleStep> steps, IReadOnlyList<string> tags = null)
        {
            TestName = testName;
            Steps = steps;
            Tags = tags ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Turns a parsed scenario into concrete cases. A plain Scenario yields one case; a
    /// Scenario Outline yields one case per Examples row with &lt;column&gt; placeholders substituted.
    /// </summary>
    public static class ScenarioStepListBuilder
    {
        private static readonly Regex PlaceholderPattern = new Regex("<([^<>]+)>", RegexOptions.Compiled);

        public static IReadOnlyList<PickleScenarioCase> Build(PickleFeature feature, PickleScenario scenario)
        {
            var steps = ResolveKeywords(feature.Background.Concat(scenario.Steps).ToList());
            var tags = feature.Tags.Concat(scenario.Tags).Select(StripTagPrefix).Distinct().ToList();

            if (scenario.Examples == null)
            {
                return new[] { new PickleScenarioCase(scenario.Name, steps, tags) };
            }

            var backgroundCount = feature.Background.Count;
            var cases = new List<PickleScenarioCase>();
            var usedNames = new HashSet<string>();
            for (var i = 0; i < scenario.Examples.Rows.Count; i++)
            {
                var row = scenario.Examples.Rows[i];
                var rowSteps = steps.Select((step, index) => index < backgroundCount ? step : Substitute(step, row)).ToList();
                var name = UniqueName(BuildName(Replace(scenario.Name, row), scenario.Examples.Columns, row), usedNames);
                var rowTags = tags.Concat(scenario.Examples.TagsForRow(i).Select(StripTagPrefix)).Distinct().ToList();
                cases.Add(new PickleScenarioCase(name, rowSteps, rowTags));
            }
            return cases;
        }

        internal static string StripTagPrefix(string tag) => tag.StartsWith("@") ? tag.Substring(1) : tag;

        /// <summary>
        /// Resolves each step's raw Gherkin keyword to the nearest preceding concrete <c>Given</c>/<c>When</c>/
        /// <c>Then</c> - there is no <c>[And]</c>/<c>[But]</c> attribute, so a snippet built from an unresolved
        /// continuation keyword would suggest the wrong one. A list whose very first step is itself a
        /// continuation keyword (a malformed feature file) defaults to <c>Given</c>.
        /// </summary>
        private static IReadOnlyList<PickleStep> ResolveKeywords(IReadOnlyList<PickleStep> steps)
        {
            var resolved = new List<PickleStep>(steps.Count);
            var current = "Given";
            foreach (var step in steps)
            {
                var trimmed = step.Keyword?.Trim();
                if (string.Equals(trimmed, "Given", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "When", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "Then", StringComparison.OrdinalIgnoreCase))
                {
                    current = char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1).ToLowerInvariant();
                }
                resolved.Add(new PickleStep(current, step.Text, step.Table, step.DocString));
            }
            return resolved;
        }

        private static PickleStep Substitute(PickleStep step, IReadOnlyDictionary<string, string> row)
        {
            var text = Replace(step.Text, row);
            var table = step.Table == null
                ? null
                : new PickleDataTable(step.Table.Rows
                    .Select(r => (IReadOnlyList<string>)r.Select(cell => Replace(cell, row)).ToList())
                    .ToList());
            var docString = step.DocString == null ? null : Replace(step.DocString, row);
            return new PickleStep(step.Keyword, text, table, docString);
        }

        /// <summary>Replaces every &lt;col&gt; in <paramref name="text"/> with <c>row[col]</c>; a placeholder with no such column is left as literal text.</summary>
        private static string Replace(string text, IReadOnlyDictionary<string, string> row) =>
            PlaceholderPattern.Replace(text, match =>
                row.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);

        static string BuildName(string title, IReadOnlyList<string> columns, IReadOnlyDictionary<string, string> row)
        {
            var sb = new StringBuilder(title).Append(" (");
            var first = true;
            foreach (var column in columns)
            {
                // Separate Examples blocks may have different headers; name a row by the columns it actually has.
                if (!row.TryGetValue(column, out var value))
                    continue;
                if (!first) sb.Append(", ");
                first = false;
                sb.Append(column).Append(": ").Append(value);
            }
            return sb.Append(')').ToString();
        }

        private static string UniqueName(string name, ISet<string> usedNames)
        {
            var candidate = name;
            for (var n = 2; usedNames.Contains(candidate); n++)
                candidate = name + " #" + n;
            usedNames.Add(candidate);
            return candidate;
        }
    }
}
