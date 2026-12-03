using System;
using System.IO;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class AgentDocsWriterTests
    {
        private string m_TempDir;

        [SetUp]
        public void SetUp() => m_TempDir = Path.Combine(Path.GetTempPath(), "pickle-agentdocs-" + Guid.NewGuid());

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_TempDir))
                Directory.Delete(m_TempDir, recursive: true);
        }

        [Test]
        public void WriteAgentsSection_FileMissing_CreatesFileWithBlock()
        {
            Directory.CreateDirectory(m_TempDir);
            var path = Path.Combine(m_TempDir, "AGENTS.md");

            var result = AgentDocsWriter.WriteAgentsSection(path, "Hello.");

            Assert.AreEqual(AgentDocsMergeStatus.Created, result.Status);
            StringAssert.Contains("Hello.", File.ReadAllText(path));
        }

        [Test]
        public void WriteAgentsSection_FileExistsWithUnrelatedContent_PreservesIt()
        {
            Directory.CreateDirectory(m_TempDir);
            var path = Path.Combine(m_TempDir, "AGENTS.md");
            var existing = "# Notes\n\nDo not remove this.\n";
            File.WriteAllText(path, existing);

            AgentDocsWriter.WriteAgentsSection(path, "Hello.");

            Assert.AreEqual($"{existing}\n{AgentDocsMerge.BeginMarker}\nHello.\n{AgentDocsMerge.EndMarker}\n", File.ReadAllText(path));
        }

        [Test]
        public void WriteAgentsSection_RunTwice_DoesNotDuplicateBlock()
        {
            Directory.CreateDirectory(m_TempDir);
            var path = Path.Combine(m_TempDir, "AGENTS.md");

            AgentDocsWriter.WriteAgentsSection(path, "Hello.");
            AgentDocsWriter.WriteAgentsSection(path, "Hello.");

            var text = File.ReadAllText(path);
            Assert.AreEqual(1, Regex.Matches(text, Regex.Escape(AgentDocsMerge.BeginMarker)).Count);
        }

        [Test]
        public void WriteAgentsSection_AmbiguousExistingFile_DoesNotModifyFile()
        {
            Directory.CreateDirectory(m_TempDir);
            var path = Path.Combine(m_TempDir, "AGENTS.md");
            var ambiguous = $"{AgentDocsMerge.BeginMarker}\nA\n{AgentDocsMerge.EndMarker}\n{AgentDocsMerge.BeginMarker}\nB\n{AgentDocsMerge.EndMarker}\n";
            File.WriteAllText(path, ambiguous);

            var result = AgentDocsWriter.WriteAgentsSection(path, "New.");

            Assert.AreEqual(AgentDocsMergeStatus.Ambiguous, result.Status);
            Assert.AreEqual(ambiguous, File.ReadAllText(path));
        }

        [Test]
        public void CopySkillFiles_CreatesNestedDirectoriesAndFiles()
        {
            var sourceDir = Path.Combine(m_TempDir, "source");
            Directory.CreateDirectory(Path.Combine(sourceDir, "references"));
            File.WriteAllText(Path.Combine(sourceDir, "SKILL.md"), "skill body");
            File.WriteAllText(Path.Combine(sourceDir, "references", "hooks-and-dependency-injection.md"), "ref body");
            var destDir = Path.Combine(m_TempDir, "pickle-bdd");

            AgentDocsWriter.CopySkillFiles(sourceDir, destDir);

            Assert.AreEqual("skill body", File.ReadAllText(Path.Combine(destDir, "SKILL.md")));
            Assert.AreEqual("ref body", File.ReadAllText(Path.Combine(destDir, "references", "hooks-and-dependency-injection.md")));
        }

        [Test]
        public void CopySkillFiles_RunTwice_OverwritesDestinationFileWithCurrentSourceContent()
        {
            var sourceDir = Path.Combine(m_TempDir, "source");
            Directory.CreateDirectory(sourceDir);
            var sourceFile = Path.Combine(sourceDir, "SKILL.md");
            File.WriteAllText(sourceFile, "original body");
            var destDir = Path.Combine(m_TempDir, "pickle-bdd");

            AgentDocsWriter.CopySkillFiles(sourceDir, destDir);
            File.WriteAllText(sourceFile, "updated body");
            AgentDocsWriter.CopySkillFiles(sourceDir, destDir);

            Assert.AreEqual("updated body", File.ReadAllText(Path.Combine(destDir, "SKILL.md")));
        }
    }
}
