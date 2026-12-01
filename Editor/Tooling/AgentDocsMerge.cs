using System.Text.RegularExpressions;

namespace HamerSoft.Pickle.Editor.Tooling
{
    public enum AgentDocsMergeStatus
    {
        Created,
        Updated,
        Ambiguous
    }

    public readonly struct AgentDocsMergeResult
    {
        public string Content { get; }
        public AgentDocsMergeStatus Status { get; }

        public AgentDocsMergeResult(string content, AgentDocsMergeStatus status)
        {
            Content = content;
            Status = status;
        }
    }

    /// <summary>
    /// Idempotently merges a Pickle-managed, marker-delimited section into an arbitrary text file
    /// (e.g. a consumer project's <c>AGENTS.md</c>) without disturbing the rest of its content.
    /// </summary>
    public static class AgentDocsMerge
    {
        public const string BeginMarker = "<!-- BEGIN PICKLE AGENTS SECTION -->";
        public const string EndMarker = "<!-- END PICKLE AGENTS SECTION -->";

        private static readonly Regex BlockPattern = new Regex(
            Regex.Escape(BeginMarker) + ".*?" + Regex.Escape(EndMarker),
            RegexOptions.Singleline);

        public static AgentDocsMergeResult Merge(string existingContent, string sectionBody)
        {
            existingContent ??= string.Empty;
            var block = $"{BeginMarker}\n{sectionBody}\n{EndMarker}\n";
            var matches = BlockPattern.Matches(existingContent);

            if (matches.Count == 0)
            {
                var content = existingContent.Length == 0 ? block : existingContent + "\n" + block;
                return new AgentDocsMergeResult(content, AgentDocsMergeStatus.Created);
            }

            if (matches.Count > 1)
                return new AgentDocsMergeResult(existingContent, AgentDocsMergeStatus.Ambiguous);

            var match = matches[0];
            var updated = existingContent.Substring(0, match.Index) + block.TrimEnd('\n') +
                          existingContent.Substring(match.Index + match.Length);
            return new AgentDocsMergeResult(updated, AgentDocsMergeStatus.Updated);
        }
    }
}
