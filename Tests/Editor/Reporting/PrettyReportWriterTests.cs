using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    [TestFixture]
    public class PrettyReportWriterTests
    {
        [Test]
        public void Format_ListsFeatureScenarioAndEachStepWithPassFail()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "Inventory pickup",
                ScenarioTestName = "Player picks up a gold coin",
                Steps = new List<PickleStepResult>
                {
                    new(stepText: "the player is standing next to a gold coin", status: PickleStepStatus.Passed, failureMessage: null),
                    new(stepText: "the player interacts with the coin", status: PickleStepStatus.Failed, failureMessage: "no step definition found"),
                }
            };

            var text = PrettyReportWriter.Format(new[] { result });

            StringAssert.Contains("Inventory pickup", text);
            StringAssert.Contains("Player picks up a gold coin", text);
            StringAssert.Contains("✔", text); // or another clear pass marker, builder's call
            StringAssert.Contains("no step definition found", text);
        }

        [Test]
        public void Drain_ReturnsRecordedResultsAndClears()
        {
            ReportAccumulator.Record(new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() });
            var drained = ReportAccumulator.Drain();
            Assert.AreEqual(1, drained.Count);
            Assert.AreEqual(0, ReportAccumulator.Drain().Count);
        }
    }
}
