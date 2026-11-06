using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CucumberExpressions;

namespace HamerSoft.Pickle.Editor.Parsing
{
    /// <summary>
    /// Compiles a step's pattern string into a <see cref="Regex"/>.
    /// A pattern starting with '^' is treated as a raw regex and compiled as-is.
    /// Any other pattern is treated as a Cucumber Expression (<c>{int}</c>, <c>{word}</c>,
    /// <c>{string}</c>, <c>{float}</c>, literal text) and compiled via the vendored
    /// Cucumber Expressions library (Plugins/CucumberExpressions.dll).
    /// </summary>
    public static class StepPatternCompiler
    {
        private static readonly IParameterTypeRegistry Registry = new BuiltInParameterTypeRegistry();

        public static Regex Compile(string pattern)
        {
            if (pattern.StartsWith("^", StringComparison.Ordinal))
            {
                return new Regex(pattern);
            }

            return new CucumberExpression(pattern, Registry).Regex;
        }

        /// <summary>
        /// A minimal <see cref="IParameterType"/> implementation for one of the
        /// built-in Cucumber Expression parameter types.
        /// </summary>
        private sealed class BuiltInParameterType : IParameterType
        {
            public BuiltInParameterType(string name, string[] regexStrings, Type parameterType)
            {
                Name = name;
                RegexStrings = regexStrings;
                ParameterType = parameterType;
            }

            public string[] RegexStrings { get; }
            public string Name { get; }
            public Type ParameterType { get; }
            public int Weight => 0;
            public bool UseForSnippets => true;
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
                new BuiltInParameterType(ParameterTypeConstants.IntParameterName, ParameterTypeConstants.IntParameterRegexps, typeof(int)),
                new BuiltInParameterType(ParameterTypeConstants.FloatParameterName, ParameterTypeConstants.FloatParameterRegexpsEn, typeof(double)),
                new BuiltInParameterType(ParameterTypeConstants.WordParameterName, ParameterTypeConstants.WordParameterRegexps, typeof(string)),
                new BuiltInParameterType(ParameterTypeConstants.StringParameterName, ParameterTypeConstants.StringParameterRegexps, typeof(string)),
            };

            public IParameterType LookupByTypeName(string name) =>
                _parameterTypes.FirstOrDefault(t => t.Name == name);

            public IEnumerable<IParameterType> GetParameterTypes() => _parameterTypes;
        }
    }
}
