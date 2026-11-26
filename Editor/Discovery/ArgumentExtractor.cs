using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>Thrown when a matched step's captures or attachments cannot be bound to a step method's parameters.</summary>
    public class PickleStepArgumentMismatchException : Exception
    {
        public PickleStepArgumentMismatchException(string message) : base(message) { }
    }

    /// <summary>Builds the argument list for invoking a step-definition method from an actual step.</summary>
    public static class ArgumentExtractor
    {
        /// <summary>
        /// Re-runs the binding's pattern against the step text, converts each capture group to the
        /// matching parameter type, and appends a trailing <see cref="PickleDataTable"/> or docstring
        /// <c>string</c> parameter when the method declares one - or, when the method declares a bindable
        /// typed <c>List&lt;T&gt;</c> or class trailing parameter instead, auto-binds it from the step's
        /// table (see ADR 0022).
        /// </summary>
        public static object[] Extract(StepBinding binding, PickleStep step)
        {
            var match = binding.Pattern.Match(step.Text);
            if (!match.Success)
            {
                throw Mismatch(binding, step, "the pattern did not match the step text");
            }

            var parameters = binding.Method.GetParameters();
            var captures = new List<string>();
            for (var i = 1; i < match.Groups.Count; i++)
            {
                var group = match.Groups[i];
                if (!group.Success)
                {
                    throw Mismatch(binding, step,
                        $"capture group {i} did not participate in the match (likely an optional group in a raw regex pattern) - every capture must produce a value");
                }

                var value = group.Value;
                if (IsStringParameter(binding, i - 1))
                {
                    value = Unquote(value);
                }
                captures.Add(value);
            }

            object trailing = null;
            var hasTrailing = false;
            if (parameters.Length == captures.Count + 1)
            {
                var last = parameters[^1].ParameterType;
                if (last == typeof(PickleDataTable))
                {
                    hasTrailing = true;
                    trailing = step.Table;
                    if (step.Table == null)
                    {
                        throw Mismatch(binding, step, "the method expects a data table but the step has none");
                    }
                }
                else if (last == typeof(string))
                {
                    hasTrailing = true;
                    trailing = step.DocString;
                    if (step.DocString == null)
                    {
                        throw Mismatch(binding, step, "the method expects a doc string but the step has none");
                    }
                }
                else if (last == typeof(PickleDocString))
                {
                    hasTrailing = true;
                    if (step.DocString == null)
                    {
                        throw Mismatch(binding, step, "the method expects a doc string but the step has none");
                    }
                    trailing = new PickleDocString(step.DocString, step.DocStringMediaType);
                }
                else if (step.Table != null && IsAutoBindableTableType(last, out var listElementType))
                {
                    hasTrailing = true;
                    trailing = BindTable(binding, step, last, listElementType, step.Table);
                }
            }

            var captureParameterCount = hasTrailing ? parameters.Length - 1 : parameters.Length;
            if (captures.Count != captureParameterCount)
            {
                throw Mismatch(binding, step,
                    $"the pattern captured {captures.Count} value(s) but the method declares {captureParameterCount} capture parameter(s)");
            }

            var args = new object[parameters.Length];
            for (var i = 0; i < captureParameterCount; i++)
            {
                var typeName = binding.ParameterTypeNames != null && i < binding.ParameterTypeNames.Count ? binding.ParameterTypeNames[i] : null;
                args[i] = Convert(binding, step, captures[i], parameters[i].ParameterType, typeName);
            }

            if (hasTrailing)
            {
                args[parameters.Length - 1] = trailing;
            }

            return args;
        }

        static bool IsStringParameter(StepBinding binding, int groupIndex)
        {
            var names = binding.ParameterTypeNames;
            return names != null && groupIndex < names.Count && names[groupIndex] == "string";
        }

        /// <summary>
        /// A Cucumber Expression <c>{string}</c> captures its surrounding quotes ("Bob" or 'Bob'); the step method
        /// wants the text between them, with escaped quotes of the same kind unescaped - the same transform
        /// Cucumber's own implementations apply. Only <c>{string}</c> captures are unquoted: a raw regex or
        /// <c>{word}</c> capture keeps exactly the text it matched.
        /// </summary>
        private static string Unquote(string raw)
        {
            if (raw.Length < 2)
            {
                return raw;
            }

            var quote = raw[0];
            if ((quote != '"' && quote != '\'') || raw[raw.Length - 1] != quote)
            {
                return raw;
            }

            var inner = raw.Substring(1, raw.Length - 2);
            return inner.Replace("\\" + quote, quote.ToString());
        }

        private static object Convert(StepBinding binding, PickleStep step, string raw, Type target, string parameterTypeName)
        {
            if (parameterTypeName != null && StepPatternCompiler.TryGetConverter(parameterTypeName, out var converter))
            {
                object result;
                try
                {
                    result = converter(raw);
                }
                catch (Exception e)
                {
                    throw Mismatch(binding, step, $"the \"{parameterTypeName}\" parameter type's converter threw for captured value \"{raw}\": {e.Message}");
                }

                if (target.IsInstanceOfType(result))
                {
                    return result;
                }

                try
                {
                    return System.Convert.ChangeType(result, target, CultureInfo.InvariantCulture);
                }
                catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
                {
                    throw Mismatch(binding, step,
                        $"the \"{parameterTypeName}\" parameter type's converter returned {result?.GetType().Name ?? "null"}, which could not be converted to {target.Name}");
                }
            }

            try
            {
                return ValueCoercion.ChangeType(raw, target);
            }
            catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
            {
                throw Mismatch(binding, step, $"could not convert captured value \"{raw}\" to {target.Name}: {e.Message}");
            }
        }

        private static bool IsAutoBindableTableType(Type t, out Type listElementType)
        {
            listElementType = null;
            if (t == typeof(PickleDataTable) || t == typeof(string) || t == typeof(object))
                return false;

            Type candidate;
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
            {
                listElementType = t.GetGenericArguments()[0];
                candidate = listElementType;
            }
            else if (t.IsClass && !t.IsAbstract)
            {
                candidate = t;
            }
            else
            {
                return false;
            }

            // A candidate that HAS a usable constructor (every value type trivially does; a class needs an
            // explicit public parameterless one) but has no settable property to receive any table data would
            // otherwise bind "successfully" into a silently all-default instance (List<int>, List<SomeEnum>,
            // Dictionary<string,string>) - reject that case here rather than let BindTable produce wrong data.
            // A candidate with NO usable constructor (e.g. a class with only a parameterized ctor, or `string`,
            // which has none) is still reported bindable here - BindTable's own MakeGenericMethod call surfaces
            // that case as a named constructor-violation mismatch instead. For a List<T> element this exactly
            // preserves the pre-existing behavior; a bare class with no parameterless constructor now reaches
            // this same named error too, where it previously fell through to the generic capture-count
            // mismatch - an improvement (a clearer, named error), not a regression, just not separately tested.
            var hasUsableConstructor = candidate.IsValueType || candidate.GetConstructor(Type.EmptyTypes) != null;
            var hasSettableProperty = candidate.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Any(p => p.GetSetMethod() != null && p.GetIndexParameters().Length == 0);

            return !hasUsableConstructor || hasSettableProperty;
        }

        private static object BindTable(StepBinding binding, PickleStep step, Type targetType, Type listElementType, PickleDataTable table)
        {
            var isList = listElementType != null;
            var genericDefinition = typeof(DataTableConverter).GetMethod(
                isList ? nameof(DataTableConverter.ToList) : nameof(DataTableConverter.ToObject));

            MethodInfo method;
            try
            {
                method = genericDefinition.MakeGenericMethod(isList ? listElementType : targetType);
            }
            catch (ArgumentException)
            {
                var badType = isList ? listElementType : targetType;
                var targetDescription = isList ? $"List<{listElementType.Name}>" : targetType.Name;
                throw Mismatch(binding, step,
                    $"the method expects a data table bound to {targetDescription}, but {badType.Name} has no public parameterless constructor");
            }

            try
            {
                return method.Invoke(null, new object[] { table });
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw; // unreachable
            }
        }

        static PickleStepArgumentMismatchException Mismatch(StepBinding binding, PickleStep step, string reason)
        {
            var expected = string.Join(", ", binding.Method.GetParameters().Select(p => p.ParameterType.Name));
            var message = new StringBuilder()
                .Append($"Cannot bind step \"{step.Text}\" to {binding.Method.DeclaringType?.Name}.{binding.Method.Name}(")
                .Append(expected)
                .Append($"): {reason}.")
                .ToString();
            return new PickleStepArgumentMismatchException(message);
        }
    }
}
