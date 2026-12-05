using System.IO;
using System.Linq;
using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class SkillTemplateContentTests
    {
        private static string ReadSkillFile(string relativePath) =>
            File.ReadAllText(Path.Combine(Path.Combine(AgentDocsScaffolder.ResolveSkillTemplatesRoot(), "pickle-bdd"), relativePath));

        [Test]
        public void SkillTemplate_ContainsExpectedFiles()
        {
            var sourceDir = Path.Combine(AgentDocsScaffolder.ResolveSkillTemplatesRoot(), "pickle-bdd");
            var relativePaths = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories)
                .Select(f => AgentDocsWriter.GetRelativePathWithForwardSlashes(f, sourceDir));

            CollectionAssert.AreEquivalent(
                new[] { "SKILL.md", "references/step-definitions.md", "references/hooks-and-dependency-injection.md", "references/parameter-types.md" },
                relativePaths);
        }

        [Test]
        public void SkillMd_HasRequiredFrontmatter()
        {
            var skillMd = ReadSkillFile("SKILL.md");
            StringAssert.StartsWith("---", skillMd);
            StringAssert.Contains("name: pickle-bdd", skillMd);
            StringAssert.Contains("description:", skillMd);
        }

        [Test]
        public void PickleCoverageSkillMd_HasRequiredFrontmatter()
        {
            var skillMd = File.ReadAllText(Path.Combine(AgentDocsScaffolder.ResolveSkillTemplatesRoot(), "pickle-coverage", "SKILL.md"));
            StringAssert.StartsWith("---", skillMd);
            StringAssert.Contains("name: pickle-coverage", skillMd);
            StringAssert.Contains("description:", skillMd);
        }

        [Test]
        public void AllSkillFiles_AreNonEmpty()
        {
            var sourceDir = Path.Combine(AgentDocsScaffolder.ResolveSkillTemplatesRoot(), "pickle-bdd");
            foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
                Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(sourceFile)), $"{sourceFile} is empty");
        }

        [Test]
        public void HooksReference_FeatureAndRunScopedExamples_UseConstructorInjectionNotMethodParameters()
        {
            var doc = ReadSkillFile("references/hooks-and-dependency-injection.md");

            StringAssert.DoesNotContain("CacheSceneLoad(FeatureContainer feature)", doc);
            StringAssert.DoesNotContain("StartServer(RunContainer run)", doc);
            StringAssert.Contains("public SceneLoadHooks(FeatureContainer feature)", doc);
            StringAssert.Contains("public SuiteSetup(RunContainer run)", doc);
        }

        [Test]
        public void StepDefinitions_CustomParameterTypeExample_DoesNotUseAReservedBuiltInName()
        {
            var doc = ReadSkillFile("references/step-definitions.md");

            StringAssert.DoesNotContain(@"[ParameterType(""color""", doc);
            StringAssert.DoesNotContain(@"Register<Color>(""color""", doc);
        }

        [Test]
        public void StepDefinitions_DoesNotClaimToObjectWorksForBareEnumsOrPrimitives()
        {
            var doc = ReadSkillFile("references/step-definitions.md");

            StringAssert.DoesNotContain("Bare value types/enums do", doc);
            StringAssert.Contains("no properties", doc);
        }
    }
}
