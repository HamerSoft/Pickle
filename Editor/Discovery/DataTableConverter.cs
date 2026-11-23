using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>Names the table header (or <see cref="DataTableConverter.ToObject{T}"/> key) a property maps to,
    /// when it doesn't line up with the property's own name under <see cref="DataTableConverter"/>'s normal
    /// case/underscore/space-insensitive matching.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class TableColumnAttribute : Attribute
    {
        public string Name { get; }
        public TableColumnAttribute(string name) => Name = name;
    }

    /// <summary>Thrown when a <see cref="PickleDataTable"/> cannot be converted to the requested type - a
    /// malformed table shape, or a cell value that cannot be coerced to its matched property's type.</summary>
    public class PickleDataTableConversionException : Exception
    {
        public PickleDataTableConversionException(string message) : base(message) { }
    }

    /// <summary>Converts a step's <see cref="PickleDataTable"/> to typed data, called manually from inside a
    /// step method's body - <see cref="ArgumentExtractor"/> itself is never involved.</summary>
    public static class DataTableConverter
    {
        /// <summary>
        /// Converts a multi-row table (header row + N data rows) to a <c>List&lt;T&gt;</c>, one <typeparamref name="T"/>
        /// per data row. Each header matches a property on <typeparamref name="T"/> by name (case/underscore/space-
        /// insensitive, or via <see cref="TableColumnAttribute"/>) - an unmatched header is ignored, an unmatched
        /// property is left at its default value.
        /// </summary>
        public static List<T> ToList<T>(this PickleDataTable table) where T : new()
        {
            var properties = PropertiesByNormalizedName<T>();
            var headers = table.Rows[0];
            var result = new List<T>();
            for (var row = 1; row < table.Rows.Count; row++)
            {
                if (table.Rows[row].Count != headers.Count)
                    throw new PickleDataTableConversionException(
                        $"ToList<{typeof(T).Name}>: row {row} has {table.Rows[row].Count} cell(s), expected {headers.Count} to match the header row.");

                var instance = new T();
                for (var col = 0; col < headers.Count; col++)
                {
                    if (!properties.TryGetValue(Normalize(headers[col]), out var property))
                        continue;
                    AssignCell(instance, property, table.Rows[row][col], row, headers[col]);
                }
                result.Add(instance);
            }
            return result;
        }

        /// <summary>
        /// Converts a two-column table (no header row - every row is a <c>(key, value)</c> pair) to one
        /// <typeparamref name="T"/> instance. Each row's first column matches a property the same way
        /// <see cref="ToList{T}"/>'s headers do - an unmatched key is ignored, an unmatched property is left at
        /// its default value. Throws <see cref="PickleDataTableConversionException"/> if the table isn't exactly
        /// two columns wide.
        /// </summary>
        public static T ToObject<T>(this PickleDataTable table) where T : new()
        {
            if (table.Rows.Count == 0 || table.Rows[0].Count != 2)
                throw new PickleDataTableConversionException(
                    $"ToObject<{typeof(T).Name}> requires a two-column table; got {(table.Rows.Count == 0 ? 0 : table.Rows[0].Count)} column(s).");

            var properties = PropertiesByNormalizedName<T>();
            var instance = new T();
            for (var row = 0; row < table.Rows.Count; row++)
            {
                if (table.Rows[row].Count != 2)
                    throw new PickleDataTableConversionException(
                        $"ToObject<{typeof(T).Name}>: row {row} has {table.Rows[row].Count} cell(s), expected 2.");

                var key = table.Rows[row][0];
                if (!properties.TryGetValue(Normalize(key), out var property))
                    continue;
                AssignCell(instance, property, table.Rows[row][1], row, key);
            }
            return instance;
        }

        private static string Normalize(string text) => text.Replace(" ", "").Replace("_", "").ToLowerInvariant();

        private static Dictionary<string, PropertyInfo> PropertiesByNormalizedName<T>()
        {
            var map = new Dictionary<string, PropertyInfo>();
            foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetSetMethod() == null)
                    continue;
                var explicitName = property.GetCustomAttribute<TableColumnAttribute>()?.Name;
                map[Normalize(explicitName ?? property.Name)] = property;
            }
            return map;
        }

        private static void AssignCell<T>(T instance, PropertyInfo property, string raw, int rowIndex, string columnLabel)
        {
            object value;
            try
            {
                if (StepPatternCompiler.TryGetConverterForType(property.PropertyType, typeof(T).Assembly, out var converter))
                {
                    var converted = converter(raw);
                    value = property.PropertyType.IsInstanceOfType(converted)
                        ? converted
                        : Convert.ChangeType(converted, property.PropertyType, CultureInfo.InvariantCulture);
                }
                else
                {
                    value = Convert.ChangeType(raw, property.PropertyType, CultureInfo.InvariantCulture);
                }
            }
            catch (PickleParameterTypeConflictException e)
            {
                throw new PickleDataTableConversionException($"row {rowIndex}, column \"{columnLabel}\": {e.Message}");
            }
            catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
            {
                throw new PickleDataTableConversionException(
                    $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\" could not convert to {property.PropertyType.Name} for property {typeof(T).Name}.{property.Name}: {e.Message}");
            }
            property.SetValue(instance, value);
        }
    }
}
