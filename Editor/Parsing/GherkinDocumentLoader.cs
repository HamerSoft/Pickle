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
                return MapFeature(document.Feature);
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

            var scenarios = feature.Children.OfType<Scenario>().Select(MapScenario).ToList();

            var tags = feature.Tags.Select(tag => tag.Name).ToList();

            return new PickleFeature(feature.Name, backgroundSteps, scenarios, tags);
        }

        private static PickleScenario MapScenario(Scenario scenario)
        {
            var steps = scenario.Steps.Select(MapStep).ToList();
            var tags = scenario.Tags.Select(tag => tag.Name).ToList();
            var examples = scenario.Examples.Select(MapExamples).FirstOrDefault();

            return new PickleScenario(scenario.Name, steps, tags, examples);
        }

        private static PickleExamples MapExamples(Examples examples)
        {
            var columns = examples.TableHeader.Cells.Select(cell => cell.Value).ToList();
            var rows = examples.TableBody
                .Select(row => MapExamplesRow(columns, row))
                .ToList();

            return new PickleExamples(columns, rows);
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

            switch (step.Argument)
            {
                case DataTable dataTable:
                    table = MapDataTable(dataTable);
                    break;
                case DocString docStringArgument:
                    docString = docStringArgument.Content;
                    break;
            }

            return new PickleStep(step.Keyword, step.Text, table, docString);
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
