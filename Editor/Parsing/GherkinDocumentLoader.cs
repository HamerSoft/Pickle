using System;
using System.Collections.Generic;
using System.Linq;
using Gherkin;
using Gherkin.Ast;

namespace HamerSoft.Pickle.Editor.Parsing
{
    /// <summary>
    /// Loads a `.feature` file via the official, vendored Cucumber Gherkin parser
    /// (<see cref="Parser"/>, from Plugins/Gherkin.dll) and maps its AST
    /// (Feature/Background/Scenario/Step/Examples/DataTable/DocString nodes) onto
    /// Pickle's own document model.
    /// </summary>
    public static class GherkinDocumentLoader
    {
        public static PickleFeature Load(string absoluteFilePath)
        {
            try
            {
                var document = new Parser().Parse(absoluteFilePath);
                return document.Feature == null
                    ? new PickleFeature(null, new List<PickleStep>(), new List<PickleScenario>())
                    : MapFeature(document.Feature);
            }
            catch (Exception ex)
            {
                throw new PickleParseException(absoluteFilePath, ex.Message);
            }
        }

        private static PickleFeature MapFeature(Feature feature)
        {
            var background = feature.Children.OfType<Background>().FirstOrDefault();
            var backgroundSteps = background != null
                ? background.Steps.Select(MapStep).ToList()
                : new List<PickleStep>();

            var scenarios = new List<PickleScenario>();
            foreach (var child in feature.Children)
            {
                switch (child)
                {
                    case Scenario scenario:
                        scenarios.Add(MapScenario(scenario, new List<PickleStep>(), new List<string>()));
                        break;
                    case Rule rule:
                        // Pickle's model is flat: a Rule's scenarios join the feature's list, each carrying the
                        // Rule's own Background steps (run after the Feature's Background) and the Rule's tags.
                        var ruleBackground = rule.Children.OfType<Background>().FirstOrDefault();
                        var ruleBackgroundSteps = ruleBackground != null
                            ? ruleBackground.Steps.Select(MapStep).ToList()
                            : new List<PickleStep>();
                        var ruleTags = rule.Tags.Select(tag => tag.Name).ToList();
                        scenarios.AddRange(rule.Children.OfType<Scenario>()
                            .Select(s => MapScenario(s, ruleBackgroundSteps, ruleTags)));
                        break;
                }
            }

            var tags = feature.Tags.Select(tag => tag.Name).ToList();

            return new PickleFeature(feature.Name, backgroundSteps, scenarios, tags);
        }

        private static PickleScenario MapScenario(Scenario scenario, IReadOnlyList<PickleStep> ruleBackground,
            IReadOnlyList<string> ruleTags)
        {
            var steps = ruleBackground.Concat(scenario.Steps.Select(MapStep)).ToList();
            var tags = ruleTags.Concat(scenario.Tags.Select(tag => tag.Name)).Distinct().ToList();
            var examples = MapExamples(scenario.Examples.ToList());

            return new PickleScenario(scenario.Name, steps, tags, examples, ruleBackground.Count);
        }

        /// <summary>Concatenates every Examples block's rows (null when the scenario has none, i.e. is not an outline).</summary>
        private static PickleExamples MapExamples(IReadOnlyList<Examples> blocks)
        {
            if (blocks.Count == 0)
                return null;

            var columns = new List<string>();
            var rows = new List<IReadOnlyDictionary<string, string>>();
            var rowTags = new List<IReadOnlyList<string>>();
            foreach (var block in blocks)
            {
                // A header-less Examples block (just the keyword) has no rows.
                if (block.TableHeader == null)
                    continue;

                var blockColumns = block.TableHeader.Cells.Select(cell => cell.Value).ToList();
                foreach (var column in blockColumns)
                {
                    if (!columns.Contains(column))
                        columns.Add(column);
                }

                var blockTags = block.Tags.Select(tag => tag.Name).ToList();
                foreach (var row in block.TableBody)
                {
                    rows.Add(MapExamplesRow(blockColumns, row));
                    rowTags.Add(blockTags);
                }
            }

            return new PickleExamples(columns, rows, rowTags);
        }

        private static IReadOnlyDictionary<string, string> MapExamplesRow(IReadOnlyList<string> columns, TableRow row)
        {
            var values = row.Cells.Select(cell => cell.Value).ToList();
            var dictionary = new Dictionary<string, string>(columns.Count);
            for (var i = 0; i < columns.Count; i++)
                dictionary[columns[i]] = values[i];
            return dictionary;
        }

        private static PickleStep MapStep(Step step)
        {
            PickleDataTable table = null;
            string docString = null;
            string docStringMediaType = null;

            switch (step.Argument)
            {
                case DataTable dataTable:
                    table = MapDataTable(dataTable);
                    break;
                case DocString docStringArgument:
                    docString = docStringArgument.Content;
                    docStringMediaType = docStringArgument.ContentType;
                    break;
            }

            return new PickleStep(step.Keyword, step.Text, table, docString, docStringMediaType);
        }

        private static PickleDataTable MapDataTable(DataTable dataTable)
        {
            var rows = dataTable.Rows
                .Select(row => (IReadOnlyList<string>)row.Cells.Select(cell => cell.Value).ToList())
                .ToList();

            return new PickleDataTable(rows);
        }
    }
}
