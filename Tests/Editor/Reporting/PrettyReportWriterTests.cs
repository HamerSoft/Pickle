using System.Collections.Generic;
using System.Linq;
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
        public void Format_FailedSkippedAndUndefinedSteps_EachGetTheirOwnDistinctMarker()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("failing step", PickleStepStatus.Failed, "boom"),
                    new("skipped step", PickleStepStatus.Skipped, null),
                    new("undefined step", PickleStepStatus.Undefined, "no step definition found"),
                }
            };

            var lines = PrettyReportWriter.Format(new[] { result }).Split('\n');

            string MarkerOf(string stepText) =>
                lines.Single(l => l.TrimEnd('\r').EndsWith(" " + stepText)).Trim().Split(' ')[0];

            var failed = MarkerOf("failing step");
            var skipped = MarkerOf("skipped step");
            var undefined = MarkerOf("undefined step");
            Assert.AreEqual("✘", failed);
            CollectionAssert.AllItemsAreUnique(new[] { failed, skipped, undefined },
                $"expected three distinct markers, got '{failed}', '{skipped}', '{undefined}'");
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
