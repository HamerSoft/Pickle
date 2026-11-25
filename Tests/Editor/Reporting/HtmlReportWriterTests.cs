using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class HtmlReportWriterTests
    {
        [Test]
        public void Format_ListsFeatureScenarioAndEachStepsStatus()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "Inventory pickup",
                ScenarioTestName = "Player picks up a gold coin",
                Steps = new List<PickleStepResult>
                {
                    new("the player is standing next to a gold coin", PickleStepStatus.Passed, null),
                    new("the player interacts with the coin", PickleStepStatus.Undefined, "no step definition found"),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("Inventory pickup", html);
            StringAssert.Contains("Player picks up a gold coin", html);
            StringAssert.Contains("no step definition found", html);
            StringAssert.Contains("Undefined", html);
        }

        [Test]
        public void Format_AStepWithAnAttachment_EmbedsItAsBase64()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "html-writer-test.png");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null,
                        new[] { new PickleAttachment("shot", "image/png", path) }),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("data:image/png;base64,", html);
        }

        [Test]
        public void Format_AScenarioWithNoStepsAndNoAttachments_StillProducesValidOutput()
        {
            var result = new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() };
            Assert.DoesNotThrow(() => HtmlReportWriter.Format(new[] { result }));
        }
    }
}
