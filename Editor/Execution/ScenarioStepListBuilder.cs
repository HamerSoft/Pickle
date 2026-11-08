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

        /// <summary>Tags that apply to this case only (an outline row's Examples-block tags), on top of the scenario's.</summary>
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
            if (scenario.Examples == null)
            {
                var steps = feature.Background.Concat(scenario.Steps).ToList();
                return new[] { new PickleScenarioCase(scenario.Name, steps) };
            }

            var cases = new List<PickleScenarioCase>();
            var usedNames = new HashSet<string>();
            for (var i = 0; i < scenario.Examples.Rows.Count; i++)
            {
                var row = scenario.Examples.Rows[i];
                var steps = feature.Background.Concat(scenario.Steps)
                    .Select(step => Substitute(step, row))
                    .ToList();
                var name = UniqueName(BuildName(scenario.Name, scenario.Examples.Columns, row), usedNames);
                cases.Add(new PickleScenarioCase(name, steps, scenario.Examples.TagsForRow(i)));
            }
            return cases;
        }

        private static PickleStep Substitute(PickleStep step, IReadOnlyDictionary<string, string> row)
        {
            var text = PlaceholderPattern.Replace(step.Text, match =>
            {
                var column = match.Groups[1].Value;
                if (!row.TryGetValue(column, out var value))
                    throw new PickleOutlinePlaceholderException(column);
                return value;
            });
            return new PickleStep(step.Keyword, text, step.Table, step.DocString);
        }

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
