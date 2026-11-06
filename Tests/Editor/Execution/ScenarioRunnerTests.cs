using System.Collections;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    class RecordingSteps
    {
        public static List<string> Calls = new();
        [Given(@"^step one$")] public void One() => Calls.Add("one");
        [When(@"^step two waits a frame$")] public IEnumerator Two() { Calls.Add("two-start"); yield return null; Calls.Add("two-end"); }
        [Then(@"^step three fails$")] public void Three() => throw new AssertionException("boom");
    }

    [TestFixture]
    public class ScenarioRunnerTests
    {
        static PickleStep Step(string text) => new PickleStep("Given", text, null, null);

        static IEnumerator Drive(IEnumerator e) { while (e.MoveNext()) yield return e.Current; }

        [Test]
        public void Run_ExecutesStepsInOrder_AndPumpsCoroutineSteps()
        {
            RecordingSteps.Calls.Clear();
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step two waits a frame") });

            var e = Drive(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry()));
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "one", "two-start", "two-end" }, RecordingSteps.Calls);
        }

        [Test]
        public void Run_RecordsEachStepResult_AndRethrowsOnFailure()
        {
            ReportAccumulator.Drain(); // clear
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step three fails") });

            Assert.Throws<AssertionException>(() =>
            {
                var e = ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry());
                while (e.MoveNext()) { }
            });

            var recorded = ReportAccumulator.Drain()[0];
            Assert.IsTrue(recorded.Steps[0].Passed);
            Assert.IsFalse(recorded.Steps[1].Passed);
        }
    }
}
