using System;
using System.Collections.Generic;
using System.Linq;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>Thrown when a tag expression (<see cref="TagExpression.Parse"/>) is malformed.</summary>
    public class PickleTagExpressionException : Exception
    {
        public PickleTagExpressionException(string message) : base(message) { }
    }

    /// <summary>
    /// A small boolean grammar over tag literals - <c>and</c>/<c>or</c>/<c>not</c>/parens - matching Cucumber's own
    /// tag-expression precedence (<c>or</c> binds loosest, then <c>and</c>, then <c>not</c>, then parens/a bare
    /// tag). Keywords are matched case-insensitively; tag literals stay case-sensitive, unchanged from the plain
    /// OR-over-a-tag-list matching ADR 0014 already established. Used by both hook tag-scoping
    /// (<see cref="HookRegistry"/>) and CI scenario filtering (<see cref="PickleTagFilter"/>).
    /// </summary>
    internal static class TagExpression
    {
        /// <summary>
        /// Parses <paramref name="expression"/> once into a predicate over a scenario's tag set. Grammar:
        /// <code>
        /// or-expr  := and-expr ( "or" and-expr )*
        /// and-expr := not-expr ( "and" not-expr )*
        /// not-expr := "not"? primary
        /// primary  := "(" or-expr ")" | TAG
        /// </code>
        /// Throws <see cref="PickleTagExpressionException"/> naming <paramref name="expression"/> when it is
        /// malformed (unbalanced parens, a dangling operator, no tokens at all, or leftover tokens after a
        /// complete expression - e.g. two tags with no operator between them).
        /// </summary>
        public static Func<IReadOnlyList<string>, bool> Parse(string expression)
        {
            var tokens = Tokenize(expression);
            var parser = new Parser(tokens, expression);
            var result = parser.ParseOr();
            if (!parser.AtEnd)
            {
                throw Malformed(expression);
            }

            return result;
        }

        private static List<string> Tokenize(string expression)
        {
            var tokens = new List<string>();
            var i = 0;
            while (i < expression.Length)
            {
                var c = expression[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                if (c == '(' || c == ')')
                {
                    tokens.Add(c.ToString());
                    i++;
                    continue;
                }

                var start = i;
                while (i < expression.Length && !char.IsWhiteSpace(expression[i]) && expression[i] != '(' && expression[i] != ')')
                {
                    i++;
                }

                tokens.Add(expression.Substring(start, i - start));
            }

            return tokens;
        }

        private static PickleTagExpressionException Malformed(string expression) =>
            new PickleTagExpressionException($"Malformed tag expression: \"{expression}\"");

        private sealed class Parser
        {
            private readonly List<string> _tokens;
            private readonly string _original;
            private int _pos;

            public Parser(List<string> tokens, string original)
            {
                _tokens = tokens;
                _original = original;
            }

            public bool AtEnd => _pos >= _tokens.Count;

            public Func<IReadOnlyList<string>, bool> ParseOr()
            {
                var left = ParseAnd();
                while (PeekIsKeyword("or"))
                {
                    _pos++;
                    var right = ParseAnd();
                    var captured = left;
                    left = tags => captured(tags) || right(tags);
                }

                return left;
            }

            private Func<IReadOnlyList<string>, bool> ParseAnd()
            {
                var left = ParseNot();
                while (PeekIsKeyword("and"))
                {
                    _pos++;
                    var right = ParseNot();
                    var captured = left;
                    left = tags => captured(tags) && right(tags);
                }

                return left;
            }

            private Func<IReadOnlyList<string>, bool> ParseNot()
            {
                if (PeekIsKeyword("not"))
                {
                    _pos++;
                    var operand = ParseNot();
                    return tags => !operand(tags);
                }

                return ParsePrimary();
            }

            private Func<IReadOnlyList<string>, bool> ParsePrimary()
            {
                if (AtEnd)
                {
                    throw Malformed(_original);
                }

                var token = _tokens[_pos];
                if (token == "(")
                {
                    _pos++;
                    var inner = ParseOr();
                    if (AtEnd || _tokens[_pos] != ")")
                    {
                        throw Malformed(_original);
                    }

                    _pos++;
                    return inner;
                }

                if (token == ")" || IsKeyword(token))
                {
                    throw Malformed(_original);
                }

                _pos++;
                var tag = ScenarioStepListBuilder.StripTagPrefix(token);
                return tags => tags.Contains(tag);
            }

            private bool PeekIsKeyword(string keyword) => !AtEnd && string.Equals(_tokens[_pos], keyword, StringComparison.OrdinalIgnoreCase);

            private static bool IsKeyword(string token) =>
                string.Equals(token, "and", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(token, "or", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(token, "not", StringComparison.OrdinalIgnoreCase);
        }
    }
}
