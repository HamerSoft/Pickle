using System.IO;
using UnityEditor;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// <c>Tools/HamerSoft/Pickle/Scaffold Agent Docs</c>: writes a vendor-neutral Pickle section
    /// into this project's root <c>AGENTS.md</c> (idempotently, via <see cref="AgentDocsMerge"/>),
    /// plus a Claude Code skill with the same content and Claude-specific triggers/progressive
    /// disclosure at <c>.claude/skills/pickle-bdd/</c>. Both outputs live outside <c>Assets/</c>,
    /// so neither needs an <see cref="AssetDatabase"/> import/refresh.
    /// </summary>
    public static class AgentDocsScaffolder
    {
        private const string MENU_PATH = "Tools/HamerSoft/Pickle/Scaffold Agent Docs";

        [MenuItem(MENU_PATH)]
        internal static void Scaffold()
        {
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            ScaffoldInto(projectRoot);
        }

        internal static void ScaffoldInto(string projectRoot)
        {
            var agentsMdPath = Path.Combine(projectRoot, "AGENTS.md");
            var result = AgentDocsWriter.WriteAgentsSection(agentsMdPath, AgentDocsContent.AgentsSectionBody);

            if (result.Status == AgentDocsMergeStatus.Ambiguous)
                Debug.LogError($"Pickle: found more than one Pickle-managed block in '{agentsMdPath}'; leaving it untouched - resolve the duplicate block manually.");
            else
                Debug.Log($"Pickle: {(result.Status == AgentDocsMergeStatus.Created ? "created" : "updated")} the Pickle section in '{agentsMdPath}'.");

            var skillRoot = Path.Combine(projectRoot, ".claude", "skills", "pickle-bdd");
            AgentDocsWriter.WriteSkillFiles(skillRoot, AgentDocsContent.SkillFiles);
            Debug.Log($"Pickle: wrote the Claude Code skill to '{skillRoot}'.");
        }
    }
}
