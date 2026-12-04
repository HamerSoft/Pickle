using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// A scenario filter: a single <see cref="TagExpression"/> string, set via the
    /// <c>PICKLE_TAG_FILTER</c> environment variable, programmatically, or from the Feature File Browser's
    /// tag filter field, consulted once per scenario at suite-build time by <see cref="GherkinSuiteAttribute"/>.
    /// A non-matching scenario is excluded from the generated fixture entirely - not <c>[Ignore]</c>d, not shown
    /// greyed-out, simply never built. Setting it from the Editor only takes effect the next time the Test
    /// Runner rebuilds its test list (e.g. after a recompile).
    /// </summary>
    public static class PickleTagFilter
    {
        private const string EnvironmentVariable = "PICKLE_TAG_FILTER";

        private static string _expression;
        private static bool _expressionRead;
        private static string _compiledFor;
        private static Func<IReadOnlyList<string>, bool> _compiled;

        /// <summary>
        /// The active filter expression. Defaults lazily, on first read, to the <c>PICKLE_TAG_FILTER</c>
        /// environment variable if never set explicitly; <c>null</c>/empty means "no filter, everything matches."
        /// </summary>
        public static string Expression
        {
            get
            {
                if (!_expressionRead)
                {
                    _expression = Environment.GetEnvironmentVariable(EnvironmentVariable);
                    _expressionRead = true;
                }

                return _expression;
            }
            set
            {
                _expression = value;
                _expressionRead = true;
            }
        }

        /// <summary>Whether <paramref name="tags"/> satisfies the active <see cref="Expression"/> - always true when none is set.</summary>
        internal static bool Matches(IReadOnlyList<string> tags)
        {
            var expression = Expression;
            if (string.IsNullOrEmpty(expression))
            {
                return true;
            }

            if (_compiled == null || _compiledFor != expression)
            {
                _compiled = TagExpression.Parse(expression);
                _compiledFor = expression;
            }

            return _compiled(tags);
        }
    }
}
