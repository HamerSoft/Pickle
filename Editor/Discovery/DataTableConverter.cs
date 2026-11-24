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
    /// step method's body, or automatically by <see cref="ArgumentExtractor"/> when a step method declares a
    /// bindable typed trailing parameter instead of <see cref="PickleDataTable"/> (see ADR 0022).</summary>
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

                // Boxed once and mutated through that same boxed reference - when T is a struct, assigning to a
                // `T instance` parameter would copy it, and PropertyInfo.SetValue on that copy would be lost the
                // moment the method returns.
                object instance = new T();
                for (var col = 0; col < headers.Count; col++)
                {
                    if (!properties.TryGetValue(Normalize(headers[col]), out var property))
                        continue;
                    AssignCell<T>(instance, property, table.Rows[row][col], row, headers[col]);
                }
                result.Add((T)instance);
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
            object instance = new T();
            for (var row = 0; row < table.Rows.Count; row++)
            {
                if (table.Rows[row].Count != 2)
                    throw new PickleDataTableConversionException(
                        $"ToObject<{typeof(T).Name}>: row {row} has {table.Rows[row].Count} cell(s), expected 2.");

                var key = table.Rows[row][0];
                if (!properties.TryGetValue(Normalize(key), out var property))
                    continue;
                AssignCell<T>(instance, property, table.Rows[row][1], row, key);
            }
            return (T)instance;
        }

        internal static string Normalize(string text) => text.Replace(" ", "").Replace("_", "").ToLowerInvariant();

        internal static Dictionary<string, PropertyInfo> PropertiesByNormalizedName<T>(bool requireSetter = true)
        {
            var map = new Dictionary<string, PropertyInfo>();
            foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (requireSetter && property.GetSetMethod() == null)
                    continue;
                if (property.GetIndexParameters().Length > 0)
                    continue;
                var explicitName = property.GetCustomAttribute<TableColumnAttribute>()?.Name;
                map[Normalize(explicitName ?? property.Name)] = property;
            }
            return map;
        }

        /// <summary>Converts <paramref name="raw"/> to <paramref name="propertyType"/> the same way <see cref="AssignCell{T}"/>
        /// does (a registered custom converter first, else <see cref="ValueCoercion"/>), but reports failure via the
        /// return value instead of throwing - for a caller that wants to compare, not bind.</summary>
        internal static bool TryConvertCell(string raw, Type propertyType, Assembly scopeAssembly, out object value)
        {
            try
            {
                if (StepPatternCompiler.TryGetConverterForType(propertyType, scopeAssembly, out var converter))
                {
                    var converted = converter(raw);
                    value = propertyType.IsInstanceOfType(converted)
                        ? converted
                        : Convert.ChangeType(converted, propertyType, CultureInfo.InvariantCulture);
                }
                else
                {
                    value = ValueCoercion.ChangeType(raw, propertyType);
                }
                return true;
            }
            catch (Exception)
            {
                // Best-effort comparison helper: any failure (a built-in coercion error, a custom
                // converter throwing its own exception type, an ambiguous-registration conflict) means
                // "couldn't convert this cell" to the caller, never an exception escaping the comparison.
                value = null;
                return false;
            }
        }

        private static void AssignCell<T>(object instance, PropertyInfo property, string raw, int rowIndex, string columnLabel)
        {
            bool hasConverter;
            Func<string, object> converter;
            try
            {
                hasConverter = StepPatternCompiler.TryGetConverterForType(property.PropertyType, typeof(T).Assembly, out converter);
            }
            catch (PickleParameterTypeConflictException e)
            {
                throw new PickleDataTableConversionException(
                    $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\": {e.Message}");
            }

            object value;
            if (hasConverter)
            {
                object converted;
                try
                {
                    converted = converter(raw);
                }
                catch (Exception e)
                {
                    throw new PickleDataTableConversionException(
                        $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\": the registered parameter type's converter threw for property {typeof(T).Name}.{property.Name}: {e.Message}");
                }

                try
                {
                    value = property.PropertyType.IsInstanceOfType(converted)
                        ? converted
                        : Convert.ChangeType(converted, property.PropertyType, CultureInfo.InvariantCulture);
                }
                catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
                {
                    throw new PickleDataTableConversionException(
                        $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\" could not convert to {property.PropertyType.Name} for property {typeof(T).Name}.{property.Name}: {e.Message}");
                }
            }
            else
            {
                try
                {
                    value = ValueCoercion.ChangeType(raw, property.PropertyType);
                }
                catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
                {
                    throw new PickleDataTableConversionException(
                        $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\" could not convert to {property.PropertyType.Name} for property {typeof(T).Name}.{property.Name}: {e.Message}");
                }
            }
            property.SetValue(instance, value);
        }
    }
}
