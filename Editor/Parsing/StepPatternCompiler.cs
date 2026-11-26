using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CucumberExpressions;
using UnityEngine;
#if UNITY_7000_0_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace HamerSoft.Pickle.Editor.Parsing
{
    /// <summary>Thrown when registering a custom Cucumber Expression parameter type conflicts with a built-in
    /// type name, or with a different pattern/source already registered under the same name.</summary>
    public class PickleParameterTypeConflictException : Exception
    {
        public PickleParameterTypeConflictException(string message) : base(message) { }
    }

    /// <summary>A compiled step pattern: its regex, plus the Cucumber Expression parameter type behind each capture group.</summary>
    public readonly struct CompiledStepPattern
    {
        public CompiledStepPattern(Regex regex, IReadOnlyList<string> parameterTypeNames)
        {
            Regex = regex;
            ParameterTypeNames = parameterTypeNames;
        }

        public Regex Regex { get; }

        /// <summary>
        /// For a Cucumber Expression, the parameter type name (<c>int</c>, <c>string</c>, ...) of each capture group, in
        /// order. Null for a raw regex, whose groups carry no type information.
        /// </summary>
        public IReadOnlyList<string> ParameterTypeNames { get; }
    }

    /// <summary>
    /// Compiles a step's pattern string into a <see cref="Regex"/>.
    /// A pattern containing a real <c>{parameter}</c> placeholder is always a Cucumber Expression, even if it
    /// happens to start with '^' or end with '$' as ordinary literal text (e.g. a price written as
    /// <c>{int}$</c>) - checking for a placeholder comes first precisely so a trailing '$' never misclassifies
    /// one. Only a pattern with no placeholder falls back to the raw-regex heuristics: it starts with '^' or
    /// ends with '$' (the Cucumber/Reqnroll convention), or uses regex-only syntax such as <c>(\d+)</c> or
    /// <c>(.*)</c> (the form the Pickle spec's own examples use). A raw regex is anchored at both ends if it is
    /// not already, so it must match the whole step text exactly like a Cucumber Expression does.
    /// Any other pattern is treated as a Cucumber Expression (<c>{int}</c>, <c>{word}</c>,
    /// <c>{string}</c>, <c>{float}</c>, <c>{long}</c>, <c>{double}</c>, <c>{byte}</c>, <c>{}</c>
    /// (the anonymous type), literal text) and compiled via the vendored
    /// Cucumber Expressions library (Plugins/CucumberExpressions.dll).
    /// </summary>
    // partial: required by [ClearCacheBetweenCodeLoads]'s code generator (Unity analyzer UAC0031), even though
    // this class has no other part - harmless on Mono, where the attribute doesn't exist at all.
    public static partial class StepPatternCompiler
    {
        private static readonly BuiltInParameterTypeRegistry _registry = new BuiltInParameterTypeRegistry();

        internal static readonly IParameterTypeRegistry Registry = _registry;

        /// <summary>Registers a custom Cucumber Expression parameter type. Re-registering the exact same
        /// <c>(name, pattern, source)</c> is a silent no-op; registering a built-in name, or a different pattern
        /// or source under an already-taken name, throws <see cref="PickleParameterTypeConflictException"/>.
        /// <paramref name="returnType"/> is the converter's real .NET return type, for <see cref="TryGetConverterForType"/>'s
        /// lookup - omitted, it defaults to <see cref="object"/>, matching every call site that doesn't care.
        /// <paramref name="sourceAssembly"/> overrides the assembly <see cref="TryGetConverterForType"/> scopes
        /// this registration to - omitted, it's derived from <paramref name="source"/>, which is enough for the
        /// attribute path (a <see cref="MethodInfo"/>) but not for the static-call path, where the registering
        /// assembly and the converter delegate's own declaring assembly can differ (e.g. a method-group
        /// reference to a framework method).</summary>
        internal static void Register(string name, string pattern, Func<string, object> converter, object source, Type returnType = null, Assembly sourceAssembly = null) =>
            _registry.Register(name, pattern, converter, source, returnType, sourceAssembly);

        /// <summary>Looks up the converter registered for <paramref name="name"/>, if any.</summary>
        internal static bool TryGetConverter(string name, out Func<string, object> converter) =>
            _registry.TryGetConverter(name, out converter);

        /// <summary>Looks up the one custom converter, registered from <paramref name="scopeAssembly"/>, whose
        /// return type is <paramref name="target"/>. <c>false</c> when none match; throws
        /// <see cref="PickleParameterTypeConflictException"/> when more than one does.</summary>
        internal static bool TryGetConverterForType(Type target, Assembly scopeAssembly, out Func<string, object> converter) =>
            _registry.TryGetConverterForType(target, scopeAssembly, out converter);

        /// <summary>Removes the named custom registration, if present. Safe to call when it is absent.</summary>
        internal static void Unregister(string name) => _registry.Unregister(name);

#if UNITY_7000_0_OR_NEWER
        [ClearCacheBetweenCodeLoads]
        static void ClearCustomParameterTypesOnCodeReload() => _registry.ClearCustomTypes();
#endif

        // A Cucumber Expression parameter, e.g. {int} or {} (anonymous). Escaped braces (\{) are literal text.
        private static readonly Regex CucumberParameter = new Regex(@"(?<!\\)\{[^{}]*\}");

        // Syntax that only means something in a regex and never appears in a sensible Cucumber Expression:
        // character-class escapes (\d, \w, \s and negations), wildcards (.*, .+, .?) and (?...) group constructs.
        // Deliberately narrow, so literal text such as brackets or pipes keeps meaning what it says.
        private static readonly Regex RegexOnlySyntax = new Regex(@"\\[dDwWsS]|\.[*+?]|\(\?");

        public static Regex Compile(string pattern)
        {
            return CompileStep(pattern).Regex;
        }

        /// <summary>Compiles <paramref name="pattern"/>, keeping track of each capture group's parameter type.</summary>
        public static CompiledStepPattern CompileStep(string pattern)
        {
            if (pattern == null)
                throw new ArgumentNullException(nameof(pattern));

            if (IsRawRegex(pattern))
                return new CompiledStepPattern(new Regex(Anchor(pattern)), null);

            var expression = new CucumberExpression(pattern, Registry);
            var typeNames = expression.ParameterTypes.Select(t => t.Name).ToList();
            return new CompiledStepPattern(expression.Regex, typeNames);
        }

        /// <summary>Whether <paramref name="pattern"/> is compiled as a raw regex rather than a Cucumber Expression.</summary>
        public static bool IsRawRegex(string pattern)
        {
            if (CucumberParameter.IsMatch(pattern))
                return false;

            if (pattern.StartsWith("^", StringComparison.Ordinal) || pattern.EndsWith("$", StringComparison.Ordinal))
                return true;

            return RegexOnlySyntax.IsMatch(pattern);
        }

        private static string Anchor(string pattern)
        {
            var anchored = pattern;
            if (!anchored.StartsWith("^", StringComparison.Ordinal))
                anchored = "^" + anchored;
            if (!anchored.EndsWith("$", StringComparison.Ordinal))
                anchored += "$";
            return anchored;
        }

        /// <summary>
        /// A minimal <see cref="IParameterType"/> implementation for one of the
        /// built-in Cucumber Expression parameter types.
        /// </summary>
        private sealed class BuiltInParameterType : IParameterType
        {
            public BuiltInParameterType(string name, string[] regexStrings, Type parameterType, bool useForSnippets, Func<string, object> converter = null)
            {
                Name = name;
                RegexStrings = regexStrings;
                ParameterType = parameterType;
                UseForSnippets = useForSnippets;
                Converter = converter;
            }

            public string[] RegexStrings { get; }
            public string Name { get; }
            public Type ParameterType { get; }
            public int Weight => 0;
            public bool UseForSnippets { get; }

            /// <summary>Non-null only for a built-in whose conversion needs more than <see cref="System.Convert.ChangeType"/>
            /// (e.g. a Unity value type) - null for every plain-primitive built-in, which converts via that fallback exactly as before.</summary>
            public Func<string, object> Converter { get; }
        }

        /// <summary>
        /// Registers the built-in Cucumber Expression parameter types this package supports:
        /// <c>{int}</c>, <c>{float}</c>, <c>{word}</c>, <c>{string}</c>, <c>{long}</c>, <c>{double}</c>,
        /// <c>{byte}</c>, and <c>{}</c> (the anonymous type). The vendored CucumberExpressions.dll ships
        /// only the parser/compiler and the regex constants for these types — it does not ship a default
        /// registry, so Pickle provides its own.
        /// </summary>
        private sealed class BuiltInParameterTypeRegistry : IParameterTypeRegistry
        {
            private readonly List<IParameterType> _parameterTypes = new List<IParameterType>
            {
                new BuiltInParameterType(ParameterTypeConstants.IntParameterName, ParameterTypeConstants.IntParameterRegexps, typeof(int), useForSnippets: true),
                new BuiltInParameterType(ParameterTypeConstants.FloatParameterName, ParameterTypeConstants.FloatParameterRegexpsEn, typeof(double), useForSnippets: true),
                new BuiltInParameterType(ParameterTypeConstants.WordParameterName, ParameterTypeConstants.WordParameterRegexps, typeof(string), useForSnippets: false),
                new BuiltInParameterType(ParameterTypeConstants.StringParameterName, ParameterTypeConstants.StringParameterRegexps, typeof(string), useForSnippets: true),
                new BuiltInParameterType("long", ParameterTypeConstants.IntParameterRegexps, typeof(long), useForSnippets: false),
                new BuiltInParameterType(ParameterTypeConstants.DoubleParameterName, ParameterTypeConstants.FloatParameterRegexpsEn, typeof(double), useForSnippets: false),
                new BuiltInParameterType("byte", ParameterTypeConstants.IntParameterRegexps, typeof(byte), useForSnippets: false),
                new BuiltInParameterType("", new[] { ParameterTypeConstants.AnonymousParameterRegex }, typeof(object), useForSnippets: false),
                new BuiltInParameterType("vector3", new[] { @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)" }, typeof(Vector3), useForSnippets: false, converter: ParseVector3),
                new BuiltInParameterType("vector2", new[] { @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)" }, typeof(Vector2), useForSnippets: false, converter: ParseVector2),
                new BuiltInParameterType("vector2int", new[] { @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*\)" }, typeof(Vector2Int), useForSnippets: false, converter: ParseVector2Int),
                new BuiltInParameterType("vector3int", new[] { @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\)" }, typeof(Vector3Int), useForSnippets: false, converter: ParseVector3Int),
                new BuiltInParameterType("quaternion", new[] { @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)" }, typeof(Quaternion), useForSnippets: false, converter: ParseQuaternion),
                new BuiltInParameterType("color", new[] { @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?" }, typeof(Color), useForSnippets: false, converter: ParseColor),
                new BuiltInParameterType("color32", new[] { @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?" }, typeof(Color32), useForSnippets: false, converter: ParseColor32),
                new BuiltInParameterType("rect", new[] { @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)" }, typeof(Rect), useForSnippets: false, converter: ParseRect),
                new BuiltInParameterType("rectint", new[] { @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\)" }, typeof(RectInt), useForSnippets: false, converter: ParseRectInt),
                new BuiltInParameterType("layermask", new[] { "\"[A-Za-z0-9_ ]+(?:,[A-Za-z0-9_ ]+)*\"" }, typeof(LayerMask), useForSnippets: false, converter: ParseLayerMask),
            };

            private static object ParseVector3(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return new Vector3(
                    float.Parse(parts[0], CultureInfo.InvariantCulture),
                    float.Parse(parts[1], CultureInfo.InvariantCulture),
                    float.Parse(parts[2], CultureInfo.InvariantCulture));
            }

            private static object ParseVector2(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return new Vector2(
                    float.Parse(parts[0], CultureInfo.InvariantCulture),
                    float.Parse(parts[1], CultureInfo.InvariantCulture));
            }

            private static object ParseVector2Int(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return new Vector2Int(
                    int.Parse(parts[0], CultureInfo.InvariantCulture),
                    int.Parse(parts[1], CultureInfo.InvariantCulture));
            }

            private static object ParseVector3Int(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return new Vector3Int(
                    int.Parse(parts[0], CultureInfo.InvariantCulture),
                    int.Parse(parts[1], CultureInfo.InvariantCulture),
                    int.Parse(parts[2], CultureInfo.InvariantCulture));
            }

            private static object ParseQuaternion(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return Quaternion.Euler(
                    float.Parse(parts[0], CultureInfo.InvariantCulture),
                    float.Parse(parts[1], CultureInfo.InvariantCulture),
                    float.Parse(parts[2], CultureInfo.InvariantCulture));
            }

            private static object ParseColor(string raw)
            {
                ColorUtility.TryParseHtmlString(raw, out var color);
                return color;
            }

            private static object ParseColor32(string raw)
            {
                ColorUtility.TryParseHtmlString(raw, out var color);
                return (Color32)color;
            }

            private static object ParseRect(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return new Rect(
                    float.Parse(parts[0], CultureInfo.InvariantCulture),
                    float.Parse(parts[1], CultureInfo.InvariantCulture),
                    float.Parse(parts[2], CultureInfo.InvariantCulture),
                    float.Parse(parts[3], CultureInfo.InvariantCulture));
            }

            private static object ParseRectInt(string raw)
            {
                var parts = raw.Trim('(', ')').Split(',');
                return new RectInt(
                    int.Parse(parts[0], CultureInfo.InvariantCulture),
                    int.Parse(parts[1], CultureInfo.InvariantCulture),
                    int.Parse(parts[2], CultureInfo.InvariantCulture),
                    int.Parse(parts[3], CultureInfo.InvariantCulture));
            }

            private static object ParseLayerMask(string raw)
            {
                var names = raw.Trim('"').Split(',').Select(n => n.Trim()).ToArray();
                foreach (var name in names)
                {
                    if (LayerMask.NameToLayer(name) < 0)
                        throw new ArgumentException($"'{name}' is not a defined layer name.");
                }
                return (LayerMask)LayerMask.GetMask(names);
            }

            private readonly HashSet<string> _builtInNames = new HashSet<string>
            {
                ParameterTypeConstants.IntParameterName,
                ParameterTypeConstants.FloatParameterName,
                ParameterTypeConstants.WordParameterName,
                ParameterTypeConstants.StringParameterName,
                "long",
                ParameterTypeConstants.DoubleParameterName,
                "byte",
                "",
                "vector3",
                "vector2",
                "vector2int",
                "vector3int",
                "quaternion",
                "color",
                "color32",
                "rect",
                "rectint",
                "layermask",
            };

            private readonly Dictionary<string, (string Pattern, Func<string, object> Converter, object Source, Type ReturnType, Assembly SourceAssembly)> _custom =
                new Dictionary<string, (string Pattern, Func<string, object> Converter, object Source, Type ReturnType, Assembly SourceAssembly)>();

            public IParameterType LookupByTypeName(string name) =>
                _parameterTypes.FirstOrDefault(t => t.Name == name);

            public IEnumerable<IParameterType> GetParameterTypes() => _parameterTypes;

            /// <summary>
            /// The assembly a registration "came from", used only when the caller doesn't already know it and
            /// pass it explicitly (<paramref name="sourceAssembly"/> on <see cref="Register"/>): the attribute
            /// path always passes the attributed <see cref="MethodInfo"/>, whose declaring type's assembly is
            /// where the converter's own code lives. A <see cref="Delegate"/>'s <see cref="MethodInfo.DeclaringType"/>
            /// is documented to be <c>null</c> for a dynamic method with no owning type - falling back to the
            /// method's <see cref="MethodInfo.Module"/> (always non-null) avoids dereferencing that. Any other
            /// <paramref name="source"/> (e.g. a raw test fixture object) falls back to its own runtime type's
            /// assembly.
            /// </summary>
            private static Assembly SourceAssemblyOf(object source) => source switch
            {
                MethodInfo mi => mi.DeclaringType?.Assembly ?? mi.Module.Assembly,
                Delegate d => d.Method.DeclaringType?.Assembly ?? d.Method.Module.Assembly,
                _ => source.GetType().Assembly,
            };

            public void Register(string name, string pattern, Func<string, object> converter, object source, Type returnType = null, Assembly sourceAssembly = null)
            {
                if (_builtInNames.Contains(name))
                    throw new PickleParameterTypeConflictException(
                        $"'{name}' is a built-in Cucumber Expression parameter type and cannot be registered.");

                if (_custom.TryGetValue(name, out var existing))
                {
                    if (existing.Pattern == pattern && Equals(existing.Source, source))
                        return; // exact repeat: idempotent no-op

                    throw new PickleParameterTypeConflictException(
                        $"A different parameter type is already registered under the name '{name}'.");
                }

                var resolvedReturnType = returnType ?? typeof(object);
                _custom[name] = (pattern, converter, source, resolvedReturnType, sourceAssembly ?? SourceAssemblyOf(source));
                _parameterTypes.Add(new BuiltInParameterType(name, new[] { pattern }, resolvedReturnType, useForSnippets: false));
            }

            public bool TryGetConverter(string name, out Func<string, object> converter)
            {
                if (_custom.TryGetValue(name, out var entry))
                {
                    converter = entry.Converter;
                    return true;
                }

                var builtIn = _parameterTypes.OfType<BuiltInParameterType>().FirstOrDefault(t => t.Name == name && t.Converter != null);
                if (builtIn != null)
                {
                    converter = builtIn.Converter;
                    return true;
                }

                converter = null;
                return false;
            }

            public bool TryGetConverterForType(Type target, Assembly scopeAssembly, out Func<string, object> converter)
            {
                var matches = _custom.Where(kv => kv.Value.ReturnType == target && kv.Value.SourceAssembly == scopeAssembly).ToList();
                if (matches.Count == 1)
                {
                    converter = matches[0].Value.Converter;
                    return true;
                }
                if (matches.Count > 1)
                {
                    throw new PickleParameterTypeConflictException(
                        $"Multiple custom parameter types registered from assembly '{scopeAssembly.GetName().Name}' return '{target.Name}': {string.Join(", ", matches.Select(m => m.Key))}.");
                }

                // No custom (per-assembly) registration claims this type - fall back to a built-in whose own
                // ParameterType matches, e.g. Vector3 for {vector3} (ADR 0037). Built-ins aren't assembly-scoped.
                var builtIn = _parameterTypes.OfType<BuiltInParameterType>().FirstOrDefault(t => t.ParameterType == target && t.Converter != null);
                if (builtIn != null)
                {
                    converter = builtIn.Converter;
                    return true;
                }

                converter = null;
                return false;
            }

            public void Unregister(string name)
            {
                if (!_custom.Remove(name))
                    return;

                _parameterTypes.RemoveAll(t => t.Name == name);
            }

            public void ClearCustomTypes()
            {
                foreach (var name in _custom.Keys.ToList())
                    Unregister(name);
            }
        }
    }
}
