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

        public static AgentDocsMergeResult Merge(string existingContent, string sectionBody)
        {
            existingContent ??= string.Empty;
            var block = $"{BeginMarker}\n{sectionBody}\n{EndMarker}\n";

            var beginCount = CountOccurrences(existingContent, BeginMarker);
            var endCount = CountOccurrences(existingContent, EndMarker);

            if (beginCount == 0 && endCount == 0)
            {
                var content = existingContent.Length == 0 ? block : existingContent + "\n" + block;
                return new AgentDocsMergeResult(content, AgentDocsMergeStatus.Created);
            }

            // Anything other than exactly one well-formed BEGIN..END pair (a lone orphan marker, more
            // than one of either, or END appearing before BEGIN) is ambiguous - never guessed at,
            // since guessing here risks silently deleting whatever sits between two markers that
            // don't actually belong to the same block.
            var beginIndex = existingContent.IndexOf(BeginMarker, System.StringComparison.Ordinal);
            var endIndex = existingContent.IndexOf(EndMarker, System.StringComparison.Ordinal);
            if (beginCount != 1 || endCount != 1 || endIndex < beginIndex)
                return new AgentDocsMergeResult(existingContent, AgentDocsMergeStatus.Ambiguous);

            var spanLength = endIndex + EndMarker.Length - beginIndex;
            var updated = existingContent.Substring(0, beginIndex) + block.TrimEnd('\n') +
                          existingContent.Substring(beginIndex + spanLength);
            return new AgentDocsMergeResult(updated, AgentDocsMergeStatus.Updated);
        }

        private static int CountOccurrences(string text, string marker)
        {
            var count = 0;
            var index = 0;
            while ((index = text.IndexOf(marker, index, System.StringComparison.Ordinal)) != -1)
            {
                count++;
                index += marker.Length;
            }

            return count;
        }
    }
}
