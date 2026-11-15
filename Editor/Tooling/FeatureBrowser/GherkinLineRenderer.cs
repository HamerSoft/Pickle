using System;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Converts one raw Gherkin line into rich text for a UI Toolkit <see cref="UnityEngine.UIElements.Label"/>,
    /// coloring the leading keyword and wrapping the rest in <c>&lt;noparse&gt;</c> so that Scenario Outline
    /// placeholders such as <c>&lt;starting&gt;</c> render literally.
    /// </summary>
    internal static class GherkinLineRenderer
    {
        private const string BlockKeywordColor = "#569CD6";
        private const string StepKeywordColor = "#C586C0";

        // Longest first, so "Scenario Outline:" is matched before "Scenario:".
        private static readonly string[] BlockKeywords =
        {
            "Scenario Outline:",
            "Background:",
            "Scenario:",
            "Examples:",
            "Feature:",
            "Rule:",
        };

        private static readonly string[] StepKeywords = { "Given", "When", "Then", "And", "But" };

        /// <summary>
        /// Returns rich text for a single Gherkin line. Leading whitespace is preserved outside any tag when a keyword
        /// is found; a line without a keyword is returned wrapped entirely in <c>&lt;noparse&gt;</c>.
        /// </summary>
        internal static string ToRichText(string line)
        {
            var trimmed = line.TrimStart();
            var leading = line.Substring(0, line.Length - trimmed.Length);

            foreach (var keyword in BlockKeywords)
            {
                if (trimmed.StartsWith(keyword, StringComparison.Ordinal))
                {
                    return Highlight(leading, keyword, trimmed.Substring(keyword.Length), BlockKeywordColor);
                }
            }

            foreach (var keyword in StepKeywords)
            {
                if (IsWholeWordPrefix(trimmed, keyword))
                {
                    return Highlight(leading, keyword, trimmed.Substring(keyword.Length), StepKeywordColor);
                }
            }

            return $"<noparse>{line}</noparse>";
        }

        private static string Highlight(string leading, string keyword, string remainder, string color)
        {
            return $"{leading}<color={color}>{keyword}</color><noparse>{remainder}</noparse>";
        }

        private static bool IsWholeWordPrefix(string text, string word)
        {
            return text.StartsWith(word, StringComparison.Ordinal)
                && (text.Length == word.Length || char.IsWhiteSpace(text[word.Length]));
        }
    }
}
