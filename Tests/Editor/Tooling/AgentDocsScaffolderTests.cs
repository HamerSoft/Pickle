using System;
using System.IO;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class AgentDocsScaffolderTests
    {
        private string m_TempDir;

        [SetUp]
        public void SetUp() => m_TempDir = Path.Combine(Path.GetTempPath(), "pickle-scaffolder-" + Guid.NewGuid());

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_TempDir))
                Directory.Delete(m_TempDir, recursive: true);
        }

        [Test]
        public void ScaffoldInto_WritesAgentsMdAndAllSkillFiles()
        {
            Directory.CreateDirectory(m_TempDir);

            AgentDocsScaffolder.ScaffoldInto(m_TempDir);

            StringAssert.Contains(AgentDocsMerge.BeginMarker, File.ReadAllText(Path.Combine(m_TempDir, "AGENTS.md")));

            var sourceDir = AgentDocsScaffolder.ResolveSkillTemplateSourceDir();
            var skillRoot = Path.Combine(m_TempDir, ".claude", "skills", "pickle-bdd");
            foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var relativePath = sourceFile.Substring(sourceDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Assert.IsTrue(File.Exists(Path.Combine(skillRoot, relativePath)), $"missing {relativePath}");
            }
        }

        [Test]
        public void ScaffoldInto_RunTwice_OverwritesSkillFilesWithCurrentContent()
        {
            Directory.CreateDirectory(m_TempDir);
            var skillMdPath = Path.Combine(m_TempDir, ".claude", "skills", "pickle-bdd", "SKILL.md");

            AgentDocsScaffolder.ScaffoldInto(m_TempDir);
            File.WriteAllText(skillMdPath, "stale content a consumer should not keep seeing");
            AgentDocsScaffolder.ScaffoldInto(m_TempDir);

            StringAssert.DoesNotContain("stale content", File.ReadAllText(skillMdPath));
        }

        [Test]
        public void ScaffoldInto_RunTwice_LeavesExactlyOneBlock()
        {
            Directory.CreateDirectory(m_TempDir);

            AgentDocsScaffolder.ScaffoldInto(m_TempDir);
            AgentDocsScaffolder.ScaffoldInto(m_TempDir);

            var agentsMd = File.ReadAllText(Path.Combine(m_TempDir, "AGENTS.md"));
            Assert.AreEqual(1, Regex.Matches(agentsMd, Regex.Escape(AgentDocsMerge.BeginMarker)).Count);
        }

        [Test]
        public void ScaffoldInto_AmbiguousExistingAgentsMd_ThrowsAndDoesNotModifyIt()
        {
            Directory.CreateDirectory(m_TempDir);
            var agentsMdPath = Path.Combine(m_TempDir, "AGENTS.md");
            var ambiguous = $"{AgentDocsMerge.BeginMarker}\nA\n{AgentDocsMerge.EndMarker}\n{AgentDocsMerge.BeginMarker}\nB\n{AgentDocsMerge.EndMarker}\n";
            File.WriteAllText(agentsMdPath, ambiguous);

            Assert.Throws<InvalidOperationException>(() => AgentDocsScaffolder.ScaffoldInto(m_TempDir));

            Assert.AreEqual(ambiguous, File.ReadAllText(agentsMdPath));
        }

        [Test]
        public void ResolveSkillTemplateSourceDir_ReturnsADirectoryContainingSkillMd()
        {
            var sourceDir = AgentDocsScaffolder.ResolveSkillTemplateSourceDir();

            Assert.IsTrue(Directory.Exists(sourceDir), $"{sourceDir} does not exist");
            Assert.IsTrue(File.Exists(Path.Combine(sourceDir, "SKILL.md")), "SKILL.md missing from resolved source dir");
        }
    }
}
