using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>Hook methods registered explicitly (no attributes), so assembly scans never pick them up.</summary>
    class ExplicitHooks
    {
        public static List<string> Calls = new();
        public void ThrowingBefore() => throw new InvalidOperationException("before boom");
        public void ThrowingAfter() => throw new InvalidOperationException("after boom");
        public void RecordingAfter() => Calls.Add("after");

        public static HookRegistry Registry(string before = null, params string[] after)
        {
            var hooks = new HookRegistry();
            if (before != null) hooks.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(before));
            foreach (var name in after) hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(name));
            return hooks;
        }
    }

    [TestFixture]
    public class ScenarioRunnerTests
    {
        [SetUp]
        public void SetUp()
        {
            ScenarioRunner.RunPendingCleanup();
            ReportAccumulator.Drain();
            ExplicitHooks.Calls.Clear();
            RecordingSteps.Calls.Clear();
        }

        static StepRegistry Registry()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            return registry;
        }

        static void RunToEnd(IEnumerator e) { while (e.MoveNext()) { } }

        [Test]
        public void Run_WhenABeforeHookThrows_RecordsTheScenarioAsFailed_SkipsTheSteps_AndStillRunsAfterHooks()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            var hooks = ExplicitHooks.Registry(nameof(ExplicitHooks.ThrowingBefore), nameof(ExplicitHooks.RecordingAfter));

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("before boom", thrown.Message);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            StringAssert.StartsWith("[BeforeScenario] ExplicitHooks.ThrowingBefore", recorded.Steps[0].StepText);
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
            CollectionAssert.IsEmpty(RecordingSteps.Calls);
        }

        [Test]
        public void Run_WhenAnAfterHookThrowsAfterAStepFailed_TheStepFailureIsWhatSurfaces_AndBothAreRecorded()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.ThrowingAfter), nameof(ExplicitHooks.RecordingAfter));

            var thrown = Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("boom", thrown.Message);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual("step three fails", recorded.Steps[0].StepText);
            Assert.IsFalse(recorded.Steps[0].Passed);
            StringAssert.StartsWith("[AfterScenario] ExplicitHooks.ThrowingAfter", recorded.Steps[1].StepText);
            Assert.AreEqual("after boom", recorded.Steps[1].FailureMessage);
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls, "a failing after-hook must not stop later after-hooks");
        }

        [Test]
        public void Run_WhenOnlyAnAfterHookThrows_ThatFailureSurfaces()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.ThrowingAfter));

            Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsTrue(recorded.Steps[0].Passed);
            Assert.IsFalse(recorded.Passed);
        }

        [Test]
        public void Run_DisposedMidScenario_RunsAfterHooks_AndRecordsTheScenarioAsAbandoned()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step two waits a frame"), Step("step one") });
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));

            var e = ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks);
            Assert.IsTrue(e.MoveNext()); // suspended inside "step two waits a frame"
            ((IDisposable)e).Dispose();

            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
            Assert.AreEqual(new[] { "two-start" }, RecordingSteps.Calls);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            Assert.IsTrue(recorded.Steps.Any(s => s.StepText == ScenarioRunner.AbandonedStepText));
        }

        [Test]
        public void Run_AbandonedWithoutDispose_IsCleanedUpBeforeTheNextScenarioStarts()
        {
            // Unity's test runner does not dispose a timed-out test's enumerator, so the next scenario has to do it.
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));
            var abandoned = ScenarioRunner.Run(new PickleScenarioCase("abandoned", new[] { Step("step two waits a frame") }),
                "F", Registry(), new ScenarioContainer(), hooks);
            Assert.IsTrue(abandoned.MoveNext());

            var next = ScenarioRunner.Run(new PickleScenarioCase("next", new[] { Step("step one") }),
                "F", Registry(), new ScenarioContainer(), new HookRegistry());
            RunToEnd(next);

            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls, "the abandoned scenario's after-hooks ran before the next one");
            var recorded = ReportAccumulator.Drain();
            Assert.AreEqual(new[] { "abandoned", "next" }, recorded.Select(r => r.ScenarioTestName).ToArray());
            Assert.IsFalse(recorded[0].Passed);
            Assert.IsTrue(recorded[1].Passed);
        }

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

        [Test]
        public void Run_RethrownStepFailure_KeepsTheStepMethodsOwnStackTrace()
        {
            ReportAccumulator.Drain();
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });

            var thrown = Assert.Throws<AssertionException>(() =>
            {
                var e = ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry());
                while (e.MoveNext()) { }
            });
            ReportAccumulator.Drain();

            StringAssert.Contains(nameof(RecordingSteps) + "." + nameof(RecordingSteps.Three), thrown.StackTrace);
        }
    }
}
