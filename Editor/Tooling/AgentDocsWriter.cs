using System.Collections.Generic;
using System.IO;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// File I/O for <see cref="AgentDocsScaffolder"/>, built on <see cref="AgentDocsMerge"/>'s pure
    /// merge logic. Takes explicit paths so it can be exercised with real temp directories in tests,
    /// without any Unity Editor API.
    /// </summary>
    public static class AgentDocsWriter
    {
        public static AgentDocsMergeResult WriteAgentsSection(string agentsMdPath, string sectionBody)
        {
            var existingContent = File.Exists(agentsMdPath) ? File.ReadAllText(agentsMdPath) : null;
            var result = AgentDocsMerge.Merge(existingContent, sectionBody);

            if (result.Status != AgentDocsMergeStatus.Ambiguous)
                File.WriteAllText(agentsMdPath, result.Content);

            return result;
        }

        public static void WriteSkillFiles(string skillRootDir, IReadOnlyDictionary<string, string> relativePathToContent)
        {
            Directory.CreateDirectory(skillRootDir);

            foreach (var entry in relativePathToContent)
            {
                var fullPath = Path.Combine(skillRootDir, entry.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.WriteAllText(fullPath, entry.Value);
            }
        }
    }
}
