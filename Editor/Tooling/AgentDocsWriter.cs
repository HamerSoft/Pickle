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

        public static void CopySkillFiles(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);

            foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var relativePath = sourceFile.Substring(sourceDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var destFile = Path.Combine(destDir, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destFile));
                File.Copy(sourceFile, destFile, overwrite: true);
            }
        }
    }
}
