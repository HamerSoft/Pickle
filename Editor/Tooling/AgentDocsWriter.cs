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
                var relativePath = GetRelativePathWithForwardSlashes(sourceFile, sourceDir);
                var destFile = Path.Combine(destDir, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destFile));

                // Plain read-then-write instead of File.Copy: File.Copy preserves the source
                // file's attributes (including read-only), which would make the destination
                // read-only too if the package was installed from a read-only cache - breaking
                // a second scaffold run's overwrite. A fresh write is always a normal file.
                File.WriteAllBytes(destFile, File.ReadAllBytes(sourceFile));
            }
        }

        /// <summary>
        /// <paramref name="fullPath"/>'s path relative to <paramref name="rootDir"/>, with
        /// <c>/</c> as the only separator regardless of platform - so the result is safe both to
        /// feed back into <see cref="Path.Combine(string, string)"/> and to compare against a
        /// forward-slash literal in a test, on any OS.
        /// </summary>
        internal static string GetRelativePathWithForwardSlashes(string fullPath, string rootDir)
        {
            return fullPath.Substring(rootDir.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace(Path.DirectorySeparatorChar, '/')
                .Replace(Path.AltDirectorySeparatorChar, '/');
        }
    }
}
