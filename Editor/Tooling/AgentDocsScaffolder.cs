using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// <c>Tools/HamerSoft/Pickle/Scaffold Agent Docs</c>: writes a vendor-neutral Pickle section
    /// into this project's root <c>AGENTS.md</c> (idempotently, via <see cref="AgentDocsMerge"/>),
    /// plus every Claude Code skill under <c>ClaudeSkillTemplate~/</c> (e.g. <c>pickle-bdd</c>) copied
    /// to <c>.claude/skills/&lt;skill-name&gt;/</c>. Both outputs live outside <c>Assets/</c>,
    /// so neither needs an <see cref="AssetDatabase"/> import/refresh. <see cref="Scaffold"/> is
    /// also the <c>-executeMethod</c> entry point for CLI/CI use; an ambiguous existing
    /// <c>AGENTS.md</c> throws rather than only logging, so an unattended run fails instead of
    /// reporting success.
    /// </summary>
    public static class AgentDocsScaffolder
    {
        private const string MENU_PATH = "Tools/HamerSoft/Pickle/Scaffold Agent Docs";

        [MenuItem(MENU_PATH)]
        public static void Scaffold()
        {
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            ScaffoldInto(projectRoot);
        }

        internal static void ScaffoldInto(string projectRoot)
        {
            // Resolve the skill templates root first: it's a cheap, side-effect-free path lookup
            // that can throw if the package can't be resolved. Doing this before touching
            // AGENTS.md means a failure here leaves the consumer project completely untouched,
            // instead of a half-done scaffold that already rewrote AGENTS.md.
            var skillTemplatesRoot = ResolveSkillTemplatesRoot();

            var agentsMdPath = Path.Combine(projectRoot, "AGENTS.md");
            var result = AgentDocsWriter.WriteAgentsSection(agentsMdPath, AgentDocsContent.AgentsSectionBody);

            if (result.Status == AgentDocsMergeStatus.Ambiguous)
                throw new InvalidOperationException($"Pickle: found more than one Pickle-managed block in '{agentsMdPath}'; leaving it untouched - resolve the duplicate block manually.");

            Debug.Log($"Pickle: {(result.Status == AgentDocsMergeStatus.Created ? "created" : "updated")} the Pickle section in '{agentsMdPath}'.");

            foreach (var skillSourceDir in Directory.GetDirectories(skillTemplatesRoot))
            {
                var skillRoot = Path.Combine(projectRoot, ".claude", "skills", Path.GetFileName(skillSourceDir));
                AgentDocsWriter.CopySkillFiles(skillSourceDir, skillRoot);
                Debug.Log($"Pickle: wrote the Claude Code skill to '{skillRoot}'.");
            }
        }

        internal static string ResolveSkillTemplatesRoot()
        {
            var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AgentDocsScaffolder).Assembly);
            if (packageInfo == null)
                throw new InvalidOperationException("Pickle: could not resolve the Pickle package's install path to locate the Claude Code skill templates.");

            return Path.Combine(packageInfo.resolvedPath, "ClaudeSkillTemplate~");
        }
    }
}
