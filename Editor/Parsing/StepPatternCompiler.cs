using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CucumberExpressions;

namespace HamerSoft.Pickle.Editor.Parsing
{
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
    /// <c>{string}</c>, <c>{float}</c>, literal text) and compiled via the vendored
    /// Cucumber Expressions library (Plugins/CucumberExpressions.dll).
    /// </summary>
    public static class StepPatternCompiler
    {
        internal static readonly IParameterTypeRegistry Registry = new BuiltInParameterTypeRegistry();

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
            public BuiltInParameterType(string name, string[] regexStrings, Type parameterType, bool useForSnippets)
            {
                Name = name;
                RegexStrings = regexStrings;
                ParameterType = parameterType;
                UseForSnippets = useForSnippets;
            }

            public string[] RegexStrings { get; }
            public string Name { get; }
            public Type ParameterType { get; }
            public int Weight => 0;
            public bool UseForSnippets { get; }
        }

        /// <summary>
        /// Registers the built-in Cucumber Expression parameter types this package supports:
        /// <c>{int}</c>, <c>{float}</c>, <c>{word}</c>, <c>{string}</c>. The vendored
        /// CucumberExpressions.dll ships only the parser/compiler and the regex constants for
        /// these types — it does not ship a default registry, so Pickle provides its own.
        /// </summary>
        private sealed class BuiltInParameterTypeRegistry : IParameterTypeRegistry
        {
            private readonly List<IParameterType> _parameterTypes = new List<IParameterType>
            {
                new BuiltInParameterType(ParameterTypeConstants.IntParameterName, ParameterTypeConstants.IntParameterRegexps, typeof(int), useForSnippets: true),
                new BuiltInParameterType(ParameterTypeConstants.FloatParameterName, ParameterTypeConstants.FloatParameterRegexpsEn, typeof(double), useForSnippets: true),
                new BuiltInParameterType(ParameterTypeConstants.WordParameterName, ParameterTypeConstants.WordParameterRegexps, typeof(string), useForSnippets: false),
                new BuiltInParameterType(ParameterTypeConstants.StringParameterName, ParameterTypeConstants.StringParameterRegexps, typeof(string), useForSnippets: true),
            };

            public IParameterType LookupByTypeName(string name) =>
                _parameterTypes.FirstOrDefault(t => t.Name == name);

            public IEnumerable<IParameterType> GetParameterTypes() => _parameterTypes;
        }
    }
}
