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

        [Test]
        public void HooksReference_FeatureAndRunScopedExamples_UseConstructorInjectionNotMethodParameters()
        {
            var doc = AgentDocsContent.SkillFiles["references/hooks-and-dependency-injection.md"];

            // Hook methods take no parameters (stated a few lines above these examples) - a feature-
            // or run-scoped container must be constructor-injected into the hook class, never passed
            // as a hook method's own parameter (that throws at runtime: HookRegistry invokes hook
            // methods with no arguments).
            StringAssert.DoesNotContain("CacheSceneLoad(FeatureContainer feature)", doc);
            StringAssert.DoesNotContain("StartServer(RunContainer run)", doc);
            StringAssert.Contains("public SceneLoadHooks(FeatureContainer feature)", doc);
            StringAssert.Contains("public SuiteSetup(RunContainer run)", doc);
        }

        [Test]
        public void StepDefinitions_CustomParameterTypeExample_DoesNotUseAReservedBuiltInName()
        {
            var doc = AgentDocsContent.SkillFiles["references/step-definitions.md"];

            // "color" is one of Pickle's own built-in Unity parameter type names (see
            // parameter-types.md's Reserved names section) - registering it as a *new* custom type
            // conflicts and is rejected, so an example that does so would fail for anyone who copies it.
            StringAssert.DoesNotContain(@"[ParameterType(""color""", doc);
            StringAssert.DoesNotContain(@"Register<Color>(""color""", doc);
        }

        [Test]
        public void StepDefinitions_DoesNotClaimToObjectWorksForBareEnumsOrPrimitives()
        {
            var doc = AgentDocsContent.SkillFiles["references/step-definitions.md"];

            // ToObject<T>/ToList<T> match table keys/headers to T's properties; a bare primitive or
            // enum has none, so calling ToObject<T>() manually for one doesn't do anything meaningful
            // either - it's not a valid alternative to auto-binding the way the original text implied.
            StringAssert.DoesNotContain("Bare value types/enums do", doc);
            StringAssert.Contains("no properties", doc);
        }
    }
}
