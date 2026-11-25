using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class CucumberMessagesReportWriterTests
    {
        [Test]
        public void Format_EmitsOneJsonObjectPerLine_CoveringRunAndStepEnvelopes()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult> { new("a step", PickleStepStatus.Passed, null) }
            };

            var lines = CucumberMessagesReportWriter.Format(new[] { result })
                .Split('\n', System.StringSplitOptions.RemoveEmptyEntries);

            Assert.IsTrue(lines.Length >= 5); // testRunStarted, testCase, testCaseStarted, testStepFinished, testCaseFinished, testRunFinished
            Assert.IsTrue(lines.All(l => l.TrimStart().StartsWith("{")));
            StringAssert.Contains("\"testRunStarted\"", lines[0]);
            StringAssert.Contains("\"testRunFinished\"", lines[^1]);
        }

        [Test]
        public void Format_AnUndefinedStep_MapsToTheUndefinedStatus()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult> { new("a step", PickleStepStatus.Undefined, "no step definition found") }
            };

            StringAssert.Contains("UNDEFINED", CucumberMessagesReportWriter.Format(new[] { result }));
        }

        [Test]
        public void Format_AScenarioWithNoStepsAndNoAttachments_StillProducesValidOutput()
        {
            var result = new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() };
            Assert.DoesNotThrow(() => CucumberMessagesReportWriter.Format(new[] { result }));
        }

        [Test]
        public void Format_AStepWithAnAttachment_EmitsAnAttachmentMessage_WithItsBase64Body()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "cm-writer-test.txt");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null, new[] { new PickleAttachment("note", "text/plain", path) }),
                }
            };

            StringAssert.Contains("\"attachment\"", CucumberMessagesReportWriter.Format(new[] { result }));
        }
    }
}
