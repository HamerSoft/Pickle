using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CucumberExpressions.Generation;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>Builds a ready-to-paste step-definition stub from a missing step's keyword and text.</summary>
    internal static class MissingStepSnippetGenerator
    {
        private static readonly Regex Placeholder = new Regex(@"\{[^{}]*\}");
        private static readonly Regex NonWord = new Regex(@"[^A-Za-z0-9]+");

        private static readonly Dictionary<Type, string> CSharpTypeNames = new Dictionary<Type, string>
        {
            [typeof(int)] = "int",
            [typeof(double)] = "double",
            [typeof(string)] = "string",
        };

        public static string Generate(string keyword, string stepText)
        {
            var expression = new CucumberExpressionGenerator(StepPatternCompiler.Registry)
                .GenerateExpressions(stepText)[0];

            var source = expression.GetSource();
            var parameterTypes = expression.GetParameterTypes();
            var parameterNames = expression.GetParameterNames();
            var parameters = string.Join(", ", parameterTypes.Select((t, i) =>
                $"{CSharpTypeName(t.ParameterType)} {parameterNames[i]}"));
            var methodName = BuildMethodName(keyword, source);
            var literalSource = EscapeForCSharpStringLiteral(source);

            return $"[{keyword}(\"{literalSource}\")]\npublic void {methodName}({parameters})\n{{\n    throw new NotImplementedException();\n}}";
        }

        private static string CSharpTypeName(Type type) =>
            CSharpTypeNames.TryGetValue(type, out var name) ? name : type.Name;

        /// <summary>
        /// The vendored generator backslash-escapes Cucumber Expression syntax characters in its source text
        /// (e.g. literal "(" becomes "\("), but a lone backslash is not a valid escape inside a C# string
        /// literal - pasted as-is, that attribute fails to compile (CS1009). Doubling every backslash, and
        /// escaping any literal quote, keeps the stub's *compiled* string value identical to <paramref name="value"/>
        /// while making its *source text* valid C#.
        /// </summary>
        private static string EscapeForCSharpStringLiteral(string value) =>
            value.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static string BuildMethodName(string keyword, string source)
        {
            var stripped = Placeholder.Replace(source, "");
            var words = NonWord.Split(stripped).Where(w => w.Length > 0);
            var pascal = string.Concat(words.Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant()));
            return keyword + (pascal.Length > 0 ? pascal : "Step");
        }
    }
}
