using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class AgentDocsContentTests
    {
        [Test]
        public void AgentsSectionBody_IsVendorNeutral()
        {
            StringAssert.DoesNotContain("claude", AgentDocsContent.AgentsSectionBody.ToLowerInvariant());
            StringAssert.DoesNotContain("anthropic", AgentDocsContent.AgentsSectionBody.ToLowerInvariant());
        }

        [Test]
        public void AgentsSectionBody_MentionsCoreTopics()
        {
            var body = AgentDocsContent.AgentsSectionBody;
            foreach (var topic in new[] { "GherkinSuite", "Cucumber Expression", "BeforeScenario", "Dry Run", "UNITY_PARAMETER_TYPES" })
                StringAssert.Contains(topic, body);
        }

        [Test]
        public void SkillFiles_ContainsExpectedKeys()
        {
            CollectionAssert.AreEquivalent(
                new[] { "SKILL.md", "references/step-definitions.md", "references/hooks-and-dependency-injection.md", "references/parameter-types.md" },
                AgentDocsContent.SkillFiles.Keys);
        }

        [Test]
        public void SkillMd_HasRequiredFrontmatter()
        {
            var skillMd = AgentDocsContent.SkillFiles["SKILL.md"];
            StringAssert.StartsWith("---", skillMd);
            StringAssert.Contains("name: pickle-bdd", skillMd);
            StringAssert.Contains("description:", skillMd);
        }

        [Test]
        public void AllSkillFiles_AreNonEmpty()
        {
            foreach (var kv in AgentDocsContent.SkillFiles)
                Assert.IsFalse(string.IsNullOrWhiteSpace(kv.Value), $"{kv.Key} is empty");
        }
    }
}
