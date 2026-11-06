using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Parsing
{
    /// <summary>
    /// Pickle's own, minimal document model for a parsed Gherkin feature file.
    /// This is a thin projection of the vendored Cucumber Gherkin parser's own AST
    /// (see <see cref="GherkinDocumentLoader"/>) — Pickle never hand-rolls Gherkin
    /// grammar parsing, it only reshapes the official parser's result into the
    /// shape the rest of the package consumes.
    /// </summary>
    public sealed class PickleFeature
    {
        public string Name { get; }
        public IReadOnlyList<PickleStep> Background { get; }
        public IReadOnlyList<PickleScenario> Scenarios { get; }

        /// <summary>Tags written above the Feature keyword, as the parser reports them (including the leading '@').</summary>
        public IReadOnlyList<string> Tags { get; }

        public PickleFeature(string name, IReadOnlyList<PickleStep> background, IReadOnlyList<PickleScenario> scenarios,
            IReadOnlyList<string> tags = null)
        {
            Name = name;
            Background = background;
            Scenarios = scenarios;
            Tags = tags ?? new List<string>();
        }
    }

    public sealed class PickleScenario
    {
        public string Name { get; }
        public IReadOnlyList<PickleStep> Steps { get; }
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Null for a plain Scenario; set for a Scenario Outline's Examples table.</summary>
        public PickleExamples Examples { get; }

        public PickleScenario(string name, IReadOnlyList<PickleStep> steps, IReadOnlyList<string> tags, PickleExamples examples)
        {
            Name = name;
            Steps = steps;
            Tags = tags;
            Examples = examples;
        }
    }

    /// <summary>
    /// The rows of every Examples block of one Scenario Outline, concatenated in file order. <see cref="Columns"/> is
    /// the union of all blocks' headers (in first-seen order); each row only holds its own block's columns.
    /// </summary>
    public sealed class PickleExamples
    {
        static readonly IReadOnlyList<string> NoTags = new string[0];

        public IReadOnlyList<string> Columns { get; }
        public IReadOnlyList<IReadOnlyDictionary<string, string>> Rows { get; }

        /// <summary>
        /// Per-row tags (the tags of the Examples block each row came from, including the leading '@'), parallel to
        /// <see cref="Rows"/>. Empty when no block was tagged.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<string>> RowTags { get; }

        public PickleExamples(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyDictionary<string, string>> rows,
            IReadOnlyList<IReadOnlyList<string>> rowTags = null)
        {
            Columns = columns;
            Rows = rows;
            RowTags = rowTags ?? new List<IReadOnlyList<string>>();
        }

        /// <summary>The tags for row <paramref name="index"/>, or none.</summary>
        public IReadOnlyList<string> TagsForRow(int index)
        {
            return index < RowTags.Count && RowTags[index] != null ? RowTags[index] : NoTags;
        }
    }

    public sealed class PickleStep
    {
        public string Keyword { get; }
        public string Text { get; }

        /// <summary>Null when the step carries no data table argument.</summary>
        public PickleDataTable Table { get; }

        /// <summary>Null when the step carries no doc string argument.</summary>
        public string DocString { get; }

        public PickleStep(string keyword, string text, PickleDataTable table, string docString)
        {
            Keyword = keyword;
            Text = text;
            Table = table;
            DocString = docString;
        }
    }

    public sealed class PickleDataTable
    {
        public IReadOnlyList<IReadOnlyList<string>> Rows { get; }

        public PickleDataTable(IReadOnlyList<IReadOnlyList<string>> rows)
        {
            Rows = rows;
        }
    }
}
