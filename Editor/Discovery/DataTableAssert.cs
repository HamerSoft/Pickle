using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    public class PickleDataTableAssertionException : Exception
    {
        public PickleDataTableAssertionException(string message) : base(message) { }
    }

    public static class DataTableAssert
    {
        public static void AssertEquals(this PickleDataTable expected, PickleDataTable actual)
        {
            if (RowsEqual(expected.Rows, actual.Rows))
                return;

            throw new PickleDataTableAssertionException("Tables were not identical:\n" + FormatDiff(expected.Rows, actual.Rows));
        }

        public static void AssertEquals<T>(this PickleDataTable expected, IEnumerable<T> actual)
        {
            var headers = expected.Rows.Count > 0 ? expected.Rows[0] : Array.Empty<string>();
            var properties = DataTableConverter.PropertiesByNormalizedName<T>(requireSetter: false);
            var scopeAssembly = typeof(T).Assembly;
            var actualList = actual.ToList();
            var rows = new List<IReadOnlyList<string>> { headers };

            for (var i = 0; i < actualList.Count; i++)
            {
                var item = actualList[i];
                var expectedRow = i + 1 < expected.Rows.Count ? expected.Rows[i + 1] : null;
                var row = new string[headers.Count];
                for (var col = 0; col < headers.Count; col++)
                {
                    if (!properties.TryGetValue(DataTableConverter.Normalize(headers[col]), out var property))
                    {
                        row[col] = "";
                        continue;
                    }

                    var actualValue = property.GetValue(item);
                    var expectedCellText = expectedRow != null && col < expectedRow.Count ? expectedRow[col] : null;

                    if (expectedCellText != null
                        && DataTableConverter.TryConvertCell(expectedCellText, property.PropertyType, scopeAssembly, out var convertedExpected)
                        && Equals(convertedExpected, actualValue))
                    {
                        row[col] = expectedCellText; // lenient match: normalize to the expected text so the
                                                      // literal diff below treats this cell as unchanged
                    }
                    else
                    {
                        row[col] = Convert.ToString(actualValue, CultureInfo.InvariantCulture) ?? "";
                    }
                }
                rows.Add(row);
            }

            expected.AssertEquals(new PickleDataTable(rows));
        }

        private static bool RowsEqual(IReadOnlyList<IReadOnlyList<string>> a, IReadOnlyList<IReadOnlyList<string>> b)
        {
            if (a.Count != b.Count)
                return false;

            for (var i = 0; i < a.Count; i++)
            {
                if (!a[i].SequenceEqual(b[i]))
                    return false;
            }
            return true;
        }

        private static string FormatDiff(IReadOnlyList<IReadOnlyList<string>> expected, IReadOnlyList<IReadOnlyList<string>> actual)
        {
            var lines = new List<string>();
            var common = Math.Min(expected.Count, actual.Count);

            for (var i = 0; i < common; i++)
            {
                if (expected[i].SequenceEqual(actual[i]))
                {
                    lines.Add(FormatRow("  ", expected[i]));
                }
                else
                {
                    lines.Add(FormatRow("- ", actual[i]));
                    lines.Add(FormatRow("+ ", expected[i]));
                }
            }

            for (var i = common; i < expected.Count; i++)
                lines.Add(FormatRow("+ ", expected[i]));

            for (var i = common; i < actual.Count; i++)
                lines.Add(FormatRow("- ", actual[i]));

            return string.Join("\n", lines);
        }

        private static string FormatRow(string marker, IReadOnlyList<string> row) =>
            marker + "| " + string.Join(" | ", row) + " |";
    }
}
