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
        public void AgentsSectionBody_StatesDefaultCoverageBehavior()
        {
            StringAssert.Contains("the same way you'd add a unit test", AgentDocsContent.AgentsSectionBody);
        }
    }
}
