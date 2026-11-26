using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Execution.BuiltInSteps;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    class RecordingSteps
    {
        public static List<string> Calls = new();
        [Given(@"^step one$")] public void One() => Calls.Add("one");
        [When(@"^step two waits a frame$")] public IEnumerator Two() { Calls.Add("two-start"); yield return null; Calls.Add("two-end"); }
        [Then(@"^step three fails$")] public void Three() => throw new AssertionException("boom");

        [When(@"^step four fails inside a nested coroutine$")]
        public IEnumerator Four() { Calls.Add("four-start"); yield return Nested.Throwing("nested boom"); Calls.Add("four-end"); }

        [When(@"^step five yields through nested coroutines$")]
        public IEnumerator Five() { Calls.Add("five-start"); yield return Nested.Recording(Calls, "inner", Nested.Recording(Calls, "innermost", null)); Calls.Add("five-end"); }
    }

    static class Nested
    {
        /// <summary>A helper coroutine (the <c>yield return Helper();</c> idiom) that waits a frame, then throws.</summary>
        public static IEnumerator Throwing(string message)
        {
            yield return null;
            throw new InvalidOperationException(message);
        }

        /// <summary>Records entering/leaving, waits a frame, and optionally runs a further nested coroutine.</summary>
        public static IEnumerator Recording(List<string> calls, string name, IEnumerator further)
        {
            calls.Add(name + "-start");
            yield return null;
            if (further != null)
                yield return further;
            calls.Add(name + "-end");
        }
    }

    /// <summary>Hook methods registered explicitly (no attributes), so assembly scans never pick them up.</summary>
    class ExplicitHooks
    {
        public static List<string> Calls = new();
        public void ThrowingBefore() => throw new InvalidOperationException("before boom");
        public void ThrowingAfter() => throw new InvalidOperationException("after boom");
        public void RecordingBefore() => Calls.Add("before");
        public void RecordingAfter() => Calls.Add("after");
        public IEnumerator NestedThrowingAfter() { yield return Nested.Throwing("after nested boom"); }
        public IEnumerator SlowAfter() { Calls.Add("slow-start"); for (var i = 0; i < 3; i++) yield return null; Calls.Add("slow-end"); }
        public IEnumerator NeverFinishingAfter() { Calls.Add("never-start"); while (true) yield return null; }

        public static HookRegistry Registry(string before = null, params string[] after)
        {
            var hooks = new HookRegistry();
            if (before != null) hooks.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(before));
            foreach (var name in after) hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(name));
            return hooks;
        }
    }

    /// <summary>Feature-level hook methods registered explicitly (no attributes), so assembly scans never pick them up.</summary>
    class ExplicitFeatureHooks
    {
        public static List<string> Calls = new();
        public void ThrowingBeforeFeature() => throw new InvalidOperationException("before-feature boom");
        public void RecordingBeforeFeature() => Calls.Add("before-feature");
        public void RecordingAfterFeature() => Calls.Add("after-feature");
        public IEnumerator NeverFinishingAfterFeature() { Calls.Add("after-feature-start"); while (true) yield return null; }
    }

    /// <summary>Constructor-injects IStepClock, mirroring EventuallySteps, to pin that the backstop's container
    /// resolves the same baseline registrations the normal path's does.</summary>
    class StepClockInjectingAfterFeatureHook
    {
        public static List<string> Calls = new();
        private readonly IStepClock _clock;
        public StepClockInjectingAfterFeatureHook(IStepClock clock) => _clock = clock;
        public void After() => Calls.Add(_clock != null ? "resolved" : "null");
    }

    /// <summary>Constructor-injects IStepContext, mirroring MixedScopeHooks' precedent of mixing step/feature-level
    /// hooks on one class, to pin that the backstop's container registers IStepContext too (I-A).</summary>
    class StepContextInjectingAfterFeatureHook
    {
        public static List<string> Calls = new();
        private readonly IStepContext _context;
        public StepContextInjectingAfterFeatureHook(IStepContext context) => _context = context;
        public void After() => Calls.Add(_context != null ? "resolved" : "null");
    }

    /// <summary>Injects FeatureContainer directly and records which instance it was given every time its
    /// BeforeFeature hook runs - used to pin that the no-ScheduledCount fallback resets FeatureContainer between
    /// successive "first" scenarios instead of leaking one feature's container (and whatever it holds) into the
    /// next (tidy-up 2).</summary>
    class FeatureContainerRegisteringHook
    {
        public static List<FeatureContainer> SeenContainers = new();
        private readonly FeatureContainer _container;
        public FeatureContainerRegisteringHook(FeatureContainer container) => _container = container;

        public void BeforeFeature() => SeenContainers.Add(_container);
    }

    class ExplicitStepHooks
    {
        public static List<string> Calls = new();
        public void ThrowingBeforeStep() => throw new InvalidOperationException("before-step boom");
        public void ThrowingAfterStep() => throw new InvalidOperationException("after-step boom");
        public void RecordingBeforeStep() => Calls.Add("before-step");
        public void RecordingAfterStep() => Calls.Add("after-step");
    }

    /// <summary>Constructor-injects IStepContext exactly like EventuallySteps does with IStepClock, to pin what a step hook observes.</summary>
    class ContextRecordingHooks
    {
        public static List<string> Log = new();
        private readonly IStepContext _context;
        public ContextRecordingHooks(IStepContext context) => _context = context;
        public void BeforeStep() => Log.Add($"before|{_context.Step.Text}|{_context.Passed}");
        public void AfterStep() => Log.Add($"after|{_context.Step.Text}|{_context.Passed}|{_context.Failure?.Message}");
    }

    /// <summary>Mixes a scenario-level hook with a step-level hook on the same IStepContext-injecting class - pins that IStepContext is resolvable from a BeforeScenario hook, not just from inside the per-step loop.</summary>
    class MixedScopeHooks
    {
        public static List<string> Calls = new();
        private readonly IStepContext _context;
        public MixedScopeHooks(IStepContext context) => _context = context;
        public void BeforeScenario() => Calls.Add("before-scenario");
        public void AfterStep() => Calls.Add($"after-step:{_context.Step.Text}");
    }

    /// <summary>Constructor-injects IScenarioContext, mirroring ContextRecordingHooks' precedent for IStepContext.</summary>
    class ScenarioContextRecordingHooks
    {
        public static List<string> Log = new();
        private readonly IScenarioContext _context;
        public ScenarioContextRecordingHooks(IScenarioContext context) => _context = context;
        public void BeforeScenario() => Log.Add($"before|{_context.Name}|{string.Join(",", _context.Tags)}|{_context.Passed}");
        public void AfterScenario() => Log.Add($"after|{_context.Name}|{_context.Passed}");
    }

    /// <summary>Constructor-injects IScenarioContext, mirroring StepContextInjectingAfterFeatureHook's precedent, to
    /// pin that the backstop's container registers IScenarioContext too.</summary>
    class ScenarioContextInjectingAfterFeatureHook
    {
        public static List<string> Calls = new();
        private readonly IScenarioContext _context;
        public ScenarioContextInjectingAfterFeatureHook(IScenarioContext context) => _context = context;
        public void After() => Calls.Add(_context != null ? "resolved" : "null");
    }

    /// <summary>Constructor-injects IStepContext, mirroring ContextRecordingHooks' existing precedent - step/hook
    /// methods themselves take no DI parameters, only what the step text's own Cucumber Expression supplies.</summary>
    class AttachingSteps
    {
        private readonly IStepContext _context;
        public AttachingSteps(IStepContext context) => _context = context;

        [Given(@"^a step that attaches a file$")]
        public void AttachOnce() => _context.Attach(new byte[] { 1, 2 }, "image/png", "shot");

        [Given(@"^a step that attaches twice$")]
        public void AttachTwice()
        {
            _context.Attach(new byte[] { 1 }, "image/png");
            _context.Attach(new byte[] { 2 }, "image/png");
        }

        [Given(@"^a step that attaches nothing$")]
        public void AttachNothing() { }

        [Given(@"^a step that attaches with no name$")]
        public void AttachWithNoName() => _context.Attach(new byte[] { 4 }, "image/png");

        [Given(@"^a step that attaches the byte (\d+) with no name$")]
        public void AttachByteWithNoName(string value) => _context.Attach(new[] { byte.Parse(value) }, "image/png");
    }

    /// <summary>A [BeforeStep] hook that attaches, then fails - pins that the attachment still lands on that
    /// step's own PickleStepResult, not dropped along with the step action it prevented.</summary>
    class AttachingThenThrowingBeforeStepHook
    {
        private readonly IStepContext _context;
        public AttachingThenThrowingBeforeStepHook(IStepContext context) => _context = context;
        public void Before()
        {
            _context.Attach(new byte[] { 5 }, "image/png", "before-step");
            throw new InvalidOperationException("before-step attach boom");
        }
    }

    /// <summary>An [AfterStep] hook that attaches on the normal (passing) path.</summary>
    class AttachingAfterStepHook
    {
        private readonly IStepContext _context;
        public AttachingAfterStepHook(IStepContext context) => _context = context;
        public void After() => _context.Attach(new byte[] { 6 }, "image/png", "after-step");
    }

    /// <summary>An [AfterFeature] hook that attaches a distinct byte on every call (no name), then fails - so two
    /// different features' forced backstops each produce a recorded result with a distinguishable file.</summary>
    class CountingAttachingThenThrowingAfterFeatureHook
    {
        public static byte Next;
        private readonly IScenarioContext _context;
        public CountingAttachingThenThrowingAfterFeatureHook(IScenarioContext context) => _context = context;
        public void After()
        {
            _context.Attach(new[] { Next++ }, "image/png");
            throw new InvalidOperationException("after boom");
        }
    }

    /// <summary>Constructor-injects IScenarioContext and attaches only when the scenario failed, mirroring the
    /// card's own "capture a screenshot only on failure" motivating case.</summary>
    class ScreenshotOnFailureHook
    {
        private readonly IScenarioContext _context;
        public ScreenshotOnFailureHook(IScenarioContext context) => _context = context;
        public void After()
        {
            if (_context.Passed == false)
                _context.Attach(new byte[] { 9 }, "image/png", "failure");
        }
    }

    /// <summary>A step and an [AfterScenario] hook that both attach with no name, same media type - the
    /// step/scenario scope-prefix collision case. Neither depends on the scenario failing.</summary>
    class UnconditionalAttachingHook
    {
        private readonly IScenarioContext _context;
        public UnconditionalAttachingHook(IScenarioContext context) => _context = context;
        public void After() => _context.Attach(new byte[] { 3 }, "image/png");
    }

    /// <summary>An [AfterFeature] hook that attaches, then fails - used to pin that
    /// RunAfterFeatureAndRecord's forced-backstop path threads its own PickleScenarioContext's
    /// Attachments into the PickleScenarioResult it records, not just the normal Run path.</summary>
    class AttachingThenThrowingAfterFeatureHook
    {
        private readonly IScenarioContext _context;
        public AttachingThenThrowingAfterFeatureHook(IScenarioContext context) => _context = context;
        public void After()
        {
            _context.Attach(new byte[] { 7 }, "image/png", "forced-attach");
            throw new InvalidOperationException("after boom");
        }
    }

    [TestFixture]
    public class ScenarioRunnerTests
    {
        [SetUp]
        public void SetUp()
        {
            ScenarioRunner.RunPendingCleanup();
            // Flush any feature left pending by a previous test (e.g. one that deliberately stops short of its
            // last scheduled scenario) - otherwise RunPendingAfterFeatures() in a later test would also sweep up
            // that stale entry and double-fire its AfterFeature hook.
            ScenarioRunner.RunPendingAfterFeatures();
            ReportAccumulator.Drain();
            ExplicitHooks.Calls.Clear();
            RecordingSteps.Calls.Clear();
            ExplicitStepHooks.Calls.Clear();
            ContextRecordingHooks.Log.Clear();
            MixedScopeHooks.Calls.Clear();
            ExplicitFeatureHooks.Calls.Clear();
            StepClockInjectingAfterFeatureHook.Calls.Clear();
            StepContextInjectingAfterFeatureHook.Calls.Clear();
            ScenarioContextRecordingHooks.Log.Clear();
            ScenarioContextInjectingAfterFeatureHook.Calls.Clear();
            FeatureContainerRegisteringHook.SeenContainers.Clear();
            PickleDiagnostics.Enabled = false;
        }

        [TearDown]
        public void TearDown()
        {
            PickleDiagnostics.Enabled = false;
        }

        static StepRegistry Registry()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            return registry;
        }

        static void RunToEnd(IEnumerator e) { while (e.MoveNext()) { } }

        /// <summary>
        /// Drives a scenario the way Unity's test runner would, and fails if Pickle ever hands a nested coroutine
        /// back to it (Unity would run that outside Pickle's error handling and abandon the scenario on a throw).
        /// </summary>
        static void RunToEndAsUnity(IEnumerator e)
        {
            while (e.MoveNext())
            {
                if (e.Current is IEnumerator)
                    throw new Exception("Pickle yielded a nested coroutine to the test runner");
            }
        }

        // ---- I-1: nested coroutines are pumped by Pickle itself ----

        [Test]
        public void Run_WhenANestedCoroutineInAStepThrows_RecordsTheRealFailure_AndRunsThisScenariosAfterHooks()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step four fails inside a nested coroutine"), Step("step one") });
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEndAsUnity(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("nested boom", thrown.Message);
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls, "after-hooks ran as part of this scenario");
            Assert.AreEqual(new[] { "four-start" }, RecordingSteps.Calls);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            Assert.AreEqual(2, recorded.Steps.Count);
            Assert.AreEqual("step four fails inside a nested coroutine", recorded.Steps[0].StepText);
            Assert.AreEqual("nested boom", recorded.Steps[0].FailureMessage);
            Assert.AreEqual(PickleStepStatus.Failed, recorded.Steps[0].Status);
            Assert.AreEqual("step one", recorded.Steps[1].StepText);
            Assert.AreEqual(PickleStepStatus.Skipped, recorded.Steps[1].Status);
            Assert.IsFalse(recorded.Steps.Any(s => s.StepText == ScenarioRunner.ABANDONED_STEP_TEXT));
        }

        [Test]
        public void Run_PumpsNestedCoroutinesInOrder_AtAnyDepth()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step five yields through nested coroutines"), Step("step one") });

            RunToEndAsUnity(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), new HookRegistry()));

            Assert.AreEqual(new[] { "five-start", "inner-start", "innermost-start", "innermost-end", "inner-end", "five-end", "one" },
                RecordingSteps.Calls);
            Assert.IsTrue(ReportAccumulator.Drain().Single().Passed);
        }

        [Test]
        public void Run_WhenANestedCoroutineInAnAfterHookThrows_RecordsIt_AndStillRunsTheOtherAfterHooks()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.NestedThrowingAfter), nameof(ExplicitHooks.RecordingAfter));

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEndAsUnity(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("after nested boom", thrown.Message);
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
            var recorded = ReportAccumulator.Drain().Single();
            StringAssert.StartsWith("[AfterScenario] ExplicitHooks.NestedThrowingAfter", recorded.Steps[1].StepText);
            Assert.AreEqual("after nested boom", recorded.Steps[1].FailureMessage);
        }

        // ---- I-2: pending cleanup of an abandoned (never disposed) scenario ----

        /// <summary>Reflects into the private static <c>PendingAfterFeature</c> dictionary, the same way the
        /// existing CoreCLR reload tests already do, to assert a feature is (or is not) still registered.</summary>
        static Dictionary<PickleFeatureRun, HookRegistry> PendingAfterFeatureField() =>
            (Dictionary<PickleFeatureRun, HookRegistry>)typeof(ScenarioRunner)
                .GetField("PendingAfterFeature", BindingFlags.NonPublic | BindingFlags.Static)
                .GetValue(null);

        static IEnumerator StartAndAbandon(HookRegistry hooks, string name = "abandoned", PickleFeatureRun feature = null)
        {
            var abandoned = ScenarioRunner.Run(new PickleScenarioCase(name, new[] { Step("step two waits a frame") }),
                "F", Registry(), new ScenarioContainer(), hooks, feature);
            Assert.IsTrue(abandoned.MoveNext()); // suspended mid-step; never resumed nor disposed (like a timeout)
            return abandoned;
        }

        [Test]
        public void RunPendingCleanup_RunsTheAbandonedScenariosAfterHooks_AndRecordsIt_ThenIsANoOp()
        {
            StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter)));
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());

            ScenarioRunner.RunPendingCleanup();

            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual("abandoned", recorded.ScenarioTestName);
            Assert.IsFalse(recorded.Passed);
            Assert.IsTrue(recorded.Steps.Any(s => s.StepText == ScenarioRunner.ABANDONED_STEP_TEXT));

            ScenarioRunner.RunPendingCleanup();
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls, "nothing pending any more: no-op");
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());
        }

#if UNITY_7000_0_OR_NEWER
        [Test]
        public void ClearPendingCleanupOnCodeReload_ClearsPendingState_SoRunPendingCleanupBecomesANoOp()
        {
            StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter)));

            var clear = typeof(ScenarioRunner).GetMethod("ClearPendingCleanupOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
            clear.Invoke(null, null);

            ScenarioRunner.RunPendingCleanup();
            CollectionAssert.IsEmpty(ExplicitHooks.Calls, "the pending scenario's after-hook must not run: the reload hook already cleared it");
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());
        }

        [Test]
        public void ClearPendingCleanupOnCodeReload_AlsoClearsPendingAfterFeature()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2); // one scenario starting registers BeforeFeature as pending; it must not finish on its own
            StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter)), feature: feature);

            var field = typeof(ScenarioRunner).GetField("PendingAfterFeature", BindingFlags.NonPublic | BindingFlags.Static);
            var pending = (Dictionary<PickleFeatureRun, HookRegistry>)field.GetValue(null);
            Assert.AreEqual(1, pending.Count, "sanity: the abandoned scenario's BeforeFeature registered the feature as pending");

            var clear = typeof(ScenarioRunner).GetMethod("ClearPendingCleanupOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
            clear.Invoke(null, null);

            CollectionAssert.IsEmpty(pending, "PendingAfterFeature must be cleared by the reload hook too");

            ScenarioRunner.RunPendingCleanup();
            CollectionAssert.IsEmpty(ExplicitHooks.Calls, "the pending scenario's after-hook must not run: the reload hook already cleared it");
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());
        }
#endif

        [Test]
        public void RunPendingCleanup_WhenTheAbandonedScenarioWasTheFeaturesLastScheduledOne_AlsoRunsAfterFeature()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(1);
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

            StartAndAbandon(hooks, feature: feature);
            ScenarioRunner.RunPendingCleanup();

            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
            Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
            ReportAccumulator.Drain();
        }

        [Test]
        public void RunPendingCleanup_WhenTheAbandonedScenarioWasNotTheFeaturesLastScheduledOne_DoesNotRunAfterFeature()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2); // one more scenario is still expected
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

            StartAndAbandon(hooks, feature: feature);
            ScenarioRunner.RunPendingCleanup();

            CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls);
            ReportAccumulator.Drain();
        }

        [Test]
        public void RunPendingAfterFeatures_ForcesEveryStillPendingFeature_ButRecordsNothingWhenNothingFailed_ThenIsANoOp()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2); // the second scenario never starts - run "stopped" early
            var hooks = new HookRegistry();
            hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)));
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
            ReportAccumulator.Drain();
            Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet");

            ScenarioRunner.RunPendingAfterFeatures();

            Assert.AreEqual(new[] { "before-feature", "after-feature" }, ExplicitFeatureHooks.Calls);
            // RecordingAfterFeature never fails, so there is nothing genuine to report - a fake "ran fine" entry
            // must not be added (see RunAfterFeatureAndRecord_WhenNothingFailed_RecordsNothing for the focused case).
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());

            ScenarioRunner.RunPendingAfterFeatures(); // nothing left pending
            Assert.AreEqual(new[] { "before-feature", "after-feature" }, ExplicitFeatureHooks.Calls);
        }

        // ---- a cut-short AfterFeature pump must unregister before it, not after, or RunPendingAfterFeatures double-fires it ----

        [Test]
        public void RunPendingCleanup_WithAnAfterFeatureHookThatNeverFinishes_UnregistersBeforeCuttingItShort_SoRunPendingAfterFeaturesDoesNotRefireIt()
        {
            // Covers the abandoned-scenario Cleanup() site: the scenario is abandoned without being disposed, and
            // is the feature's last scheduled one, so Cleanup() itself fires AfterFeature - which here never
            // finishes and gets cut short by RunPendingCleanup()'s bounded pump.
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(1);
            var hooks = ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter));
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.NeverFinishingAfterFeature)));

            StartAndAbandon(hooks, feature: feature);
            ScenarioRunner.RunPendingCleanup(); // cuts the never-finishing AfterFeature hook short

            Assert.AreEqual(new[] { "after-feature-start" }, ExplicitFeatureHooks.Calls, "the hook body was entered exactly once");
            CollectionAssert.IsEmpty(PendingAfterFeatureField(), "unregistered before the pump, so it must not survive being cut short");

            ScenarioRunner.RunPendingAfterFeatures(); // the other path: must be a no-op, nothing pending

            Assert.AreEqual(new[] { "after-feature-start" }, ExplicitFeatureHooks.Calls, "must not be fired a second time");
            ReportAccumulator.Drain();
        }

        [Test]
        public void RunPendingAfterFeatures_WithAnAfterFeatureHookThatNeverFinishes_UnregistersBeforeCuttingItShort_AndRecordsExactlyOnce_ThenIsANoOp()
        {
            // Covers the RunAfterFeatureAndRecord site: the feature's remaining scenario never starts (as if the
            // run stopped early), leaving it pending until the run-end backstop forces its AfterFeature - which
            // here never finishes and gets cut short by RunPendingAfterFeatures()'s bounded pump.
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2); // the second scenario never starts
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.NeverFinishingAfterFeature)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
            ReportAccumulator.Drain();
            CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet");

            // I-B: a backstop-forced cut-short pump is also logged to the console, since this run's scenario has
            // already finished (green) and nothing else would otherwise surface it.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Pickle: \\[AfterFeature\\] forced for feature 'F' was cut short"));
            ScenarioRunner.RunPendingAfterFeatures(); // cuts the never-finishing AfterFeature hook short

            Assert.AreEqual(new[] { "after-feature-start" }, ExplicitFeatureHooks.Calls, "the hook body was entered exactly once");
            CollectionAssert.IsEmpty(PendingAfterFeatureField(), "unregistered before the pump, so it must not survive being cut short");
            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual("[AfterFeature, forced]", recorded.ScenarioTestName);
            Assert.IsTrue(recorded.Steps.Any(s => s.FailureMessage == ScenarioRunner.AfterFeatureHooksCutShortText),
                "the cut-short result is still recorded (Record() runs in a finally now) even though the pump never finished");

            ScenarioRunner.RunPendingAfterFeatures(); // must be a no-op now

            Assert.AreEqual(new[] { "after-feature-start" }, ExplicitFeatureHooks.Calls, "must not be fired a second time");
            CollectionAssert.IsEmpty(ReportAccumulator.Drain(), "no second report entry for a feature that is no longer pending");
        }

        [Test]
        public void Run_DisposedMidAfterFeaturePump_UnregistersBeforeThePump_SoRunPendingAfterFeaturesDoesNotRefireIt()
        {
            // Covers the normal-completion path inside Run itself: the scenario is the feature's last scheduled
            // one, so Run fires AfterFeature directly - which here never finishes and is cut short by disposing
            // Run's own enumerator mid-pump (the same way a Unity test timeout would abandon it).
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(1);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.NeverFinishingAfterFeature)));

            var e = ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature);
            Assert.IsTrue(e.MoveNext()); // runs BeforeFeature/BeforeScenario/step/AfterScenario synchronously, suspends inside the never-finishing AfterFeature hook
            ((IDisposable)e).Dispose();

            Assert.AreEqual(new[] { "after-feature-start" }, ExplicitFeatureHooks.Calls, "the hook body was entered exactly once");
            CollectionAssert.IsEmpty(PendingAfterFeatureField(), "unregistered before the pump, so it must not survive a dispose mid-pump");

            ScenarioRunner.RunPendingAfterFeatures(); // must be a no-op, nothing pending

            Assert.AreEqual(new[] { "after-feature-start" }, ExplicitFeatureHooks.Calls, "must not be fired a second time");
            ReportAccumulator.Drain();
        }

        [Test]
        public void RunPendingCleanupFor_OnlyCleansUpTheScenarioOfTheNamedTest()
        {
            StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter)));

            ScenarioRunner.RunPendingCleanupFor("Some.Other.Test");
            CollectionAssert.IsEmpty(ExplicitHooks.Calls, "another test's notification must not touch this scenario");

            ScenarioRunner.RunPendingCleanupFor(TestContext.CurrentContext.Test.FullName);
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
            Assert.AreEqual("abandoned", ReportAccumulator.Drain().Single().ScenarioTestName);
        }

        [Test]
        public void RunPendingCleanup_WithAnAfterHookThatNeverFinishes_GivesUp_AndRecordsThatItWasCutShort()
        {
            StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.NeverFinishingAfter), nameof(ExplicitHooks.RecordingAfter)));

            ScenarioRunner.RunPendingCleanup(); // must return rather than spin forever

            Assert.AreEqual(new[] { "never-start" }, ExplicitHooks.Calls);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            Assert.IsTrue(recorded.Steps.Any(s => s.FailureMessage == ScenarioRunner.AfterHooksCutShortText));
        }

        [Test]
        public void Run_FinishesAPendingCleanupAcrossFrames_BeforeItsOwnSteps()
        {
            StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.SlowAfter)));
            RecordingSteps.Calls.Clear();

            var next = ScenarioRunner.Run(new PickleScenarioCase("next", new[] { Step("step one") }),
                "F", Registry(), new ScenarioContainer(), new HookRegistry());
            Assert.IsTrue(next.MoveNext());
            Assert.AreEqual(new[] { "slow-start" }, ExplicitHooks.Calls, "the multi-frame after-hook yields frames instead of spinning");
            CollectionAssert.IsEmpty(RecordingSteps.Calls);

            RunToEnd(next);

            Assert.AreEqual(new[] { "slow-start", "slow-end" }, ExplicitHooks.Calls);
            Assert.AreEqual(new[] { "one" }, RecordingSteps.Calls);
            var recorded = ReportAccumulator.Drain();
            Assert.AreEqual(new[] { "abandoned", "next" }, recorded.Select(r => r.ScenarioTestName).ToArray());
            Assert.IsFalse(recorded[0].Passed);
            Assert.IsTrue(recorded[1].Passed);
        }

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
        public void Run_OnlyRunsATaggedBeforeHook_WhenTheScenariosTagsMatch_AndSkipsANonMatchingAfterHook()
        {
            ExplicitHooks.Calls.Clear();
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui" });
            var hooks = new HookRegistry();
            hooks.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingBefore)), new[] { "ui" });
            hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingAfter)), new[] { "smoke" });

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

            Assert.AreEqual(new[] { "before" }, ExplicitHooks.Calls);
        }

        [Test]
        public void Run_RunsATaggedAfterHook_WhenTheScenariosTagsMatch_EvenWhenNoBeforeHookDoes()
        {
            ExplicitHooks.Calls.Clear();
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "smoke" });
            var hooks = new HookRegistry();
            hooks.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingBefore)), new[] { "ui" });
            hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingAfter)), new[] { "smoke" });

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls);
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
            Assert.IsTrue(recorded.Steps.Any(s => s.StepText == ScenarioRunner.ABANDONED_STEP_TEXT));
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

        // ---- BeforeStep/AfterStep ----

        [Test]
        public void Run_WhenABeforeStepHookThrows_SkipsTheStepAction_RecordsItKeyedByTheStepText_AndStillRunsAfterStep()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            var hooks = new HookRegistry();
            hooks.AddBeforeStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.ThrowingBeforeStep)));
            hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingAfterStep)));

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("before-step boom", thrown.Message);
            CollectionAssert.IsEmpty(RecordingSteps.Calls, "the step's own action must never run");
            Assert.AreEqual(new[] { "after-step" }, ExplicitStepHooks.Calls);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual(1, recorded.Steps.Count);
            Assert.AreEqual("step one", recorded.Steps[0].StepText);
            Assert.IsFalse(recorded.Steps[0].Passed);
            StringAssert.StartsWith("[BeforeStep] ExplicitStepHooks.ThrowingBeforeStep: before-step boom", recorded.Steps[0].FailureMessage);
        }

        [Test]
        public void Run_WhenAnAfterStepHookThrowsOnAPassingStep_TheScenarioFails_WithASeparateReportEntry()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            var hooks = new HookRegistry();
            hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.ThrowingAfterStep)));

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("after-step boom", thrown.Message);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            Assert.AreEqual("step one", recorded.Steps[0].StepText);
            Assert.IsTrue(recorded.Steps[0].Passed);
            StringAssert.StartsWith("[AfterStep] ExplicitStepHooks.ThrowingAfterStep (after: step one)", recorded.Steps[1].StepText);
            Assert.AreEqual("after-step boom", recorded.Steps[1].FailureMessage);
        }

        [Test]
        public void Run_WhenAnAfterStepHookThrowsAfterTheStepItselfFailed_TheStepFailureIsWhatSurfaces_AndBothAreRecorded()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
            var hooks = new HookRegistry();
            hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.ThrowingAfterStep)));

            var thrown = Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual("boom", thrown.Message);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual("step three fails", recorded.Steps[0].StepText);
            Assert.IsFalse(recorded.Steps[0].Passed);
            StringAssert.StartsWith("[AfterStep] ExplicitStepHooks.ThrowingAfterStep (after: step three fails)", recorded.Steps[1].StepText);
            Assert.AreEqual("after-step boom", recorded.Steps[1].FailureMessage);
        }

        [Test]
        public void Run_RunsBeforeStepAndAfterStepHooksAroundEveryStep_InOrder()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step two waits a frame") });
            var hooks = new HookRegistry();
            hooks.AddBeforeStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingBeforeStep)));
            hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingAfterStep)));

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

            Assert.AreEqual(new[] { "before-step", "after-step", "before-step", "after-step" }, ExplicitStepHooks.Calls);
            Assert.AreEqual(new[] { "one", "two-start", "two-end" }, RecordingSteps.Calls);
            Assert.IsTrue(ReportAccumulator.Drain().Single().Passed);
        }

        [Test]
        public void Run_StepHooks_AreScopedByTheScenariosTags_LikeScenarioHooks()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui" });
            var hooks = new HookRegistry();
            hooks.AddBeforeStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingBeforeStep)), new[] { "ui" });
            hooks.AddAfterStep(typeof(ExplicitStepHooks).GetMethod(nameof(ExplicitStepHooks.RecordingAfterStep)), new[] { "smoke" });

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

            Assert.AreEqual(new[] { "before-step" }, ExplicitStepHooks.Calls);
        }

        [Test]
        public void Run_IStepContext_ReflectsTheCurrentStepsTextAndOutcome_AndIsResetBetweenSteps()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step three fails") });
            var hooks = new HookRegistry();
            hooks.AddBeforeStep(typeof(ContextRecordingHooks).GetMethod(nameof(ContextRecordingHooks.BeforeStep)));
            hooks.AddAfterStep(typeof(ContextRecordingHooks).GetMethod(nameof(ContextRecordingHooks.AfterStep)));

            Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            Assert.AreEqual(new[]
            {
                "before|step one|",
                "after|step one|True|",
                "before|step three fails|",
                "after|step three fails|False|boom",
            }, ContextRecordingHooks.Log);
            ReportAccumulator.Drain();
        }

        [Test]
        public void Run_AClassInjectingIStepContext_IsResolvableFromABeforeScenarioHook()
        {
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            var hooks = new HookRegistry();
            hooks.AddBeforeScenario(typeof(MixedScopeHooks).GetMethod(nameof(MixedScopeHooks.BeforeScenario)));
            hooks.AddAfterStep(typeof(MixedScopeHooks).GetMethod(nameof(MixedScopeHooks.AfterStep)));

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

            Assert.AreEqual(new[] { "before-scenario", "after-step:step one" }, MixedScopeHooks.Calls);
            Assert.IsTrue(ReportAccumulator.Drain().Single().Passed);
        }

        [Test]
        public void Run_IScenarioContext_ReflectsNameTagsAndOutcome_AcrossBeforeAndAfterScenario()
        {
            ScenarioContextRecordingHooks.Log.Clear();
            var hooks = new HookRegistry();
            hooks.AddBeforeScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.BeforeScenario)));
            hooks.AddAfterScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.AfterScenario)));
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui", "smoke" });
            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));
            Assert.AreEqual(new[] { "before|t|ui,smoke|", "after|t|True" }, ScenarioContextRecordingHooks.Log);
        }

        [Test]
        public void Run_IScenarioContext_PassedIsFalse_WhenAStepFails()
        {
            ScenarioContextRecordingHooks.Log.Clear();
            var hooks = new HookRegistry();
            hooks.AddAfterScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.AfterScenario)));
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
            Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));
            Assert.AreEqual(new[] { "after|t|False" }, ScenarioContextRecordingHooks.Log);
        }

        [Test]
        public void RunPendingCleanup_IScenarioContext_PassedIsFalse_ForAnAbandonedScenario()
        {
            ScenarioContextRecordingHooks.Log.Clear();
            var hooks = new HookRegistry();
            hooks.AddAfterScenario(typeof(ScenarioContextRecordingHooks).GetMethod(nameof(ScenarioContextRecordingHooks.AfterScenario)));
            StartAndAbandon(hooks);
            ScenarioRunner.RunPendingCleanup();
            Assert.AreEqual(new[] { "after|abandoned|False" }, ScenarioContextRecordingHooks.Log);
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
        public void Run_AppendsASnippet_ToAMissingStepFailure()
        {
            ReportAccumulator.Drain();
            var registry = new StepRegistry(); // nothing scanned - every step is missing
            var scenarioCase = new PickleScenarioCase("t",
                new[] { Step("the sphere rotates to 45 degrees over 1.5 seconds") });

            var thrown = Assert.Throws<PickleMissingStepException>(() =>
            {
                var e = ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry());
                while (e.MoveNext()) { }
            });

            StringAssert.Contains(
                "[Given(\"the sphere rotates to {int} degrees over {float} seconds\")]", thrown.Message);
            ReportAccumulator.Drain();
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

        // ---- BeforeFeature/AfterFeature ----

        [Test]
        public void Run_WithAFeature_FiresBeforeFeatureOnlyOnTheFirstOfTwoScheduledScenarios()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
            Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls);

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
            Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls, "BeforeFeature must not run again for the second scenario");
            ReportAccumulator.Drain();
        }

        [Test]
        public void Run_WithAFeature_FiresAfterFeatureOnlyOnceTheLastOfTwoScheduledScenariosFinishes()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
            CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls);

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature));
            Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
            ReportAccumulator.Drain();
        }

        [Test]
        public void Run_WithNoFeatureArgument_NeverFiresFeatureHooks_AndBehavesExactlyAsBefore()
        {
            var hooks = new HookRegistry();
            hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks));

            CollectionAssert.IsEmpty(ExplicitFeatureHooks.Calls);
            Assert.IsTrue(ReportAccumulator.Drain().Single().Passed);
        }

        [Test]
        public void Run_WhenBeforeFeatureThrows_FailsOnlyTheTriggeringScenario_SkipsItsBeforeScenarioAndSteps_ButStillRunsAfterScenario()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(1);
            var hooks = new HookRegistry();
            hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.ThrowingBeforeFeature)));
            hooks.AddAfterScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.RecordingAfter)));

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature)));

            Assert.AreEqual("before-feature boom", thrown.Message);
            CollectionAssert.IsEmpty(RecordingSteps.Calls, "BeforeScenario/steps must never run after a BeforeFeature failure");
            Assert.AreEqual(new[] { "after" }, ExplicitHooks.Calls, "AfterScenario still runs");
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            StringAssert.StartsWith("[BeforeFeature] ExplicitFeatureHooks.ThrowingBeforeFeature", recorded.Steps[0].StepText);
        }

        [Test]
        public void Run_WhenAfterFeatureThrowsOnAnOtherwisePassingScenario_ItBecomesThatScenariosFailure()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(1);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingAfter))); // reuses the existing "after boom" fixture

            var thrown = Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("t", new[] { Step("step one") }), "F", Registry(), new ScenarioContainer(), hooks, feature)));

            Assert.AreEqual("after boom", thrown.Message);
            var recorded = ReportAccumulator.Drain().Single();
            Assert.IsFalse(recorded.Passed);
            Assert.IsTrue(recorded.Steps[0].Passed, "the step itself passed");
            StringAssert.StartsWith("[AfterFeature] ExplicitHooks.ThrowingAfter", recorded.Steps[1].StepText);
        }

        [Test]
        public void Run_FeatureHooks_AreScopedByTheFeaturesOwnTags_NotTheScenarios()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly, new[] { "slow" });
            feature.SetScheduledCount(1);
            var hooks = new HookRegistry();
            hooks.AddBeforeFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingBeforeFeature)), new[] { "slow" });
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") }, new[] { "ui" }); // scenario tags are irrelevant here

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks, feature));

            Assert.AreEqual(new[] { "before-feature" }, ExplicitFeatureHooks.Calls);
            ReportAccumulator.Drain();
        }

        // ---- Task 8: the backstop's reporting must not add fake entries, and its container must carry the same baseline registrations the normal path's does ----

        [Test]
        public void RunAfterFeatureAndRecord_WhenNothingFailed_RecordsNothing()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
            ExplicitFeatureHooks.Calls.Clear();

            // Register it pending the same way BeforeFeature already does, then force it via the public entry point.
            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            ScenarioRunner.RunPendingAfterFeatures(); // nothing pending - the scenario above already completed and self-fired

            // Re-register it pending by hand via a second feature instance that never gets its own AfterFeature through Run,
            // to isolate RunAfterFeatureAndRecord's own recording behavior from Run's.
            var pendingOnly = new PickleFeatureRun("F2", GetType().Assembly);
            pendingOnly.SetScheduledCount(2);
            var hooks2 = new HookRegistry();
            hooks2.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", Array.Empty<PickleStep>()), "F2",
                Registry(), new ScenarioContainer(pendingOnly.FeatureContainer), hooks2, pendingOnly));
            ReportAccumulator.Drain();

            ScenarioRunner.RunPendingAfterFeatures();

            Assert.AreEqual(new[] { "after-feature", "after-feature" }, ExplicitFeatureHooks.Calls);
            CollectionAssert.IsEmpty(ReportAccumulator.Drain(), "a successful forced AfterFeature with no failures must not add a fake report entry");
        }

        [Test]
        public void RunAfterFeatureAndRecord_WhenAHookFails_StillRecordsIt()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingAfter))); // reuses the existing "after boom" fixture, registered as an AfterFeature hook here

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            // I-B: the scenario that triggered this forced AfterFeature has already finished (green), so a hook
            // failure here can only ever reach pickle-report.txt unless it is also logged to the console.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Pickle: \\[AfterFeature\\] ExplicitHooks\\.ThrowingAfter failed for feature 'F'"));
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("InvalidOperationException: after boom"));
            ScenarioRunner.RunPendingAfterFeatures();

            var recorded = ReportAccumulator.Drain().Single();
            StringAssert.StartsWith("[AfterFeature] ExplicitHooks.ThrowingAfter", recorded.Steps[0].StepText);
        }

        [Test]
        public void RunAfterFeatureAndRecord_WhenAHookAttachesAndFails_RecordsTheAttachmentOnTheForcedScenarioResult()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(AttachingThenThrowingAfterFeatureHook).GetMethod(nameof(AttachingThenThrowingAfterFeatureHook.After)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Pickle: \\[AfterFeature\\].*failed for feature 'F'"));
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("InvalidOperationException: after boom"));
            ScenarioRunner.RunPendingAfterFeatures();

            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual("forced-attach", recorded.Attachments.Single().Name);
        }

        [Test]
        public void RunAfterFeatureAndRecord_BuildsAContainer_WithIStepContextRegisteredToo()
        {
            // I-A: the normal path (Run) registers IStepContext into the scenario's container before any hook
            // runs, so an [AfterFeature] hook class that also injects IStepContext (mirroring MixedScopeHooks'
            // precedent of mixing step/feature-level hooks on one class) must resolve it on the backstop path too.
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(StepContextInjectingAfterFeatureHook).GetMethod(nameof(StepContextInjectingAfterFeatureHook.After)));
            StepContextInjectingAfterFeatureHook.Calls.Clear();

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            ScenarioRunner.RunPendingAfterFeatures();

            Assert.AreEqual(new[] { "resolved" }, StepContextInjectingAfterFeatureHook.Calls, "IStepContext must resolve on the backstop path, not just the normal one");
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());
        }

        [Test]
        public void RunAfterFeatureAndRecord_BuildsAContainer_WithIScenarioContextRegisteredToo()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ScenarioContextInjectingAfterFeatureHook).GetMethod(nameof(ScenarioContextInjectingAfterFeatureHook.After)));
            ScenarioContextInjectingAfterFeatureHook.Calls.Clear();

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            ScenarioRunner.RunPendingAfterFeatures();

            Assert.AreEqual(new[] { "resolved" }, ScenarioContextInjectingAfterFeatureHook.Calls,
                "IScenarioContext must resolve on the backstop path, not just the normal one");
        }

        [Test]
        public void MarkScenarioStarted_WithNoScheduledCount_ResetsFeatureContainer_SoEachFirstScenarioGetsAFreshOne()
        {
            // Tidy-up 2: with no ScheduledCount ever set (every direct ScenarioRunner.Run caller that bypasses
            // GherkinSuiteAttribute/PrettyReportCallbacks), MarkScenarioStarted() returns true on every call -
            // every scenario is treated as its own "first". Without resetting the lazily-built FeatureContainer
            // between such calls, a BeforeFeature hook's registrations from one "first" would leak into the next.
            var feature = new PickleFeatureRun("F", GetType().Assembly); // no SetScheduledCount call
            var hooks = new HookRegistry();
            hooks.AddBeforeFeature(typeof(FeatureContainerRegisteringHook).GetMethod(nameof(FeatureContainerRegisteringHook.BeforeFeature)));

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", new[] { Step("step one") }), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("two", new[] { Step("step one") }), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            Assert.AreEqual(2, FeatureContainerRegisteringHook.SeenContainers.Count, "BeforeFeature must fire again as its own independent 'first' under the fallback");
            Assert.AreNotSame(FeatureContainerRegisteringHook.SeenContainers[0], FeatureContainerRegisteringHook.SeenContainers[1],
                "the second call's hook must get a fresh FeatureContainer, not a leftover from the first call");
        }

        [Test]
        public void RunAfterFeatureAndRecord_BuildsAContainer_WithTheSameBaselineRegistrationsTheNormalPathHas()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(StepClockInjectingAfterFeatureHook).GetMethod(nameof(StepClockInjectingAfterFeatureHook.After)));
            StepClockInjectingAfterFeatureHook.Calls.Clear();

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            ReportAccumulator.Drain();

            ScenarioRunner.RunPendingAfterFeatures();

            Assert.AreEqual(new[] { "resolved" }, StepClockInjectingAfterFeatureHook.Calls, "IStepClock must resolve on the backstop path, not just the normal one");
            CollectionAssert.IsEmpty(ReportAccumulator.Drain());
        }

        // ---- diagnostic logging (PickleDiagnostics.Enabled) ----

        [Test]
        public void Run_WhenDiagnosticsAreDisabled_LogsNothing()
        {
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry()));

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Run_WhenDiagnosticsAreEnabled_LogsScenarioStart_EachStep_AndScenarioFinish()
        {
            PickleDiagnostics.Enabled = true;
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("my scenario", new[] { Step("step one"), Step("step two waits a frame") });

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry()));

            LogAssert.Expect(LogType.Log, "[Pickle] Scenario started: my scenario");
            LogAssert.Expect(LogType.Log, "[Pickle] Step: step one");
            LogAssert.Expect(LogType.Log, "[Pickle] Step: step two waits a frame");
            LogAssert.Expect(LogType.Log, "[Pickle] Scenario finished: my scenario - Passed");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Run_WhenDiagnosticsAreEnabled_AndAStepFails_LogsScenarioFinishedAsFailed()
        {
            PickleDiagnostics.Enabled = true;
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("my scenario", new[] { Step("step three fails") });

            Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry())));

            LogAssert.Expect(LogType.Log, "[Pickle] Scenario started: my scenario");
            LogAssert.Expect(LogType.Log, "[Pickle] Step: step three fails");
            LogAssert.Expect(LogType.Log, "[Pickle] Scenario finished: my scenario - Failed");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Run_AnUnboundStep_RecordsUndefinedNotFailed()
        {
            var hooks = new HookRegistry();
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("a step nobody defined") });
            var container = new ScenarioContainer();
            // Scan only RecordingSteps: a whole-assembly scan also picks up ColorParameterTypeSteps, whose {swatch}
            // type is only registered by another fixture, and that invalid pattern would mask the missing step.
            var registry = new StepRegistry();
            registry.ScanType(typeof(RecordingSteps));
            ReportAccumulator.Drain(); // clear any carry-over from a previous test

            Assert.Throws<PickleMissingStepException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, container, hooks)));

            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual(PickleStepStatus.Undefined, recorded.Steps.Single().Status);
        }

        [Test]
        public void Run_AStepThatThrows_StillRecordsFailedNotUndefined()
        {
            var hooks = new HookRegistry();
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            ReportAccumulator.Drain();

            Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks)));

            var recorded = ReportAccumulator.Drain().Single();
            Assert.AreEqual(PickleStepStatus.Failed, recorded.Steps.Single().Status);
        }

        [Test]
        public void Run_AFailingStep_RecordsEveryRemainingStepAsSkipped()
        {
            RecordingSteps.Calls.Clear();
            var hooks = new HookRegistry();
            var scenarioCase = new PickleScenarioCase("t", new[]
            {
                Step("step three fails"), Step("step one"), Step("step one"),
            });
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            ReportAccumulator.Drain();

            Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks)));

            var steps = ReportAccumulator.Drain().Single().Steps;
            Assert.AreEqual(3, steps.Count);
            Assert.AreEqual(PickleStepStatus.Failed, steps[0].Status);
            Assert.AreEqual(PickleStepStatus.Skipped, steps[1].Status);
            Assert.AreEqual(PickleStepStatus.Skipped, steps[2].Status);
            CollectionAssert.IsEmpty(RecordingSteps.Calls, "a Skipped step's own method must never run");
        }

        [Test]
        public void Attach_OnAStep_RecordsThePickleAttachment_OnThatStepsOwnResult()
        {
            var hooks = new HookRegistry();
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(AttachingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("a step that attaches a file") });
            ReportAccumulator.Drain();

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks));

            var attachment = ReportAccumulator.Drain().Single().Steps.Single().Attachments.Single();
            Assert.AreEqual("shot", attachment.Name);
            Assert.AreEqual("image/png", attachment.MediaType);
            CollectionAssert.AreEqual(new byte[] { 1, 2 }, File.ReadAllBytes(attachment.Path));
        }

        [Test]
        public void Attach_IsClearedBetweenSteps_ButTheFileCounterIsNot()
        {
            var hooks = new HookRegistry();
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(AttachingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[]
            {
                Step("a step that attaches twice"), Step("a step that attaches nothing"),
            });
            ReportAccumulator.Drain();

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks));

            var steps = ReportAccumulator.Drain().Single().Steps;
            Assert.AreEqual(2, steps[0].Attachments.Count);
            CollectionAssert.IsEmpty(steps[1].Attachments, "a later step must not see an earlier step's attachments");
            // The two files from step 0 must themselves be distinct (the per-scenario counter advanced, not reset).
            Assert.AreNotEqual(steps[0].Attachments[0].Path, steps[0].Attachments[1].Path);
        }

        [Test]
        public void Attach_OnIScenarioContext_FromAnAfterScenarioHook_RecordsOnTheScenarioResult()
        {
            var hooks = new HookRegistry();
            hooks.AddAfterScenario(typeof(ScreenshotOnFailureHook).GetMethod(nameof(ScreenshotOnFailureHook.After)));
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(RecordingSteps).Assembly);
            ReportAccumulator.Drain();

            Assert.Throws<AssertionException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks)));

            var scenario = ReportAccumulator.Drain().Single();
            Assert.AreEqual("failure", scenario.Attachments.Single().Name);
        }

        [Test]
        public void Attach_FromAStepAndFromAnAfterScenarioHook_InTheSameScenario_DoNotCollide()
        {
            var hooks = new HookRegistry();
            hooks.AddAfterScenario(typeof(UnconditionalAttachingHook).GetMethod(nameof(UnconditionalAttachingHook.After)));
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(AttachingSteps).Assembly);
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("a step that attaches with no name") });
            ReportAccumulator.Drain();

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks));

            var scenario = ReportAccumulator.Drain().Single();
            var stepAttachment = scenario.Steps.Single().Attachments.Single();
            var scenarioAttachment = scenario.Attachments.Single();
            Assert.AreNotEqual(stepAttachment.Path, scenarioAttachment.Path);
            Assert.AreEqual(4, File.ReadAllBytes(stepAttachment.Path)[0]);
            Assert.AreEqual(3, File.ReadAllBytes(scenarioAttachment.Path)[0]);
        }

        [Test]
        public void Attach_TwoSameNamedScenariosInDifferentFeatures_DoNotOverwriteEachOthersFiles()
        {
            // Scenario names are only deduplicated within one feature's own suite, so two .feature files can each
            // contain "Scenario: Happy path" - the attachment folder must be keyed on feature + scenario.
            var hooks = new HookRegistry();
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(AttachingSteps).Assembly);
            ReportAccumulator.Drain();

            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("Happy path",
                    new[] { Step("a step that attaches the byte 11 with no name") }),
                "Feature A", registry, new ScenarioContainer(), hooks));
            RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("Happy path",
                    new[] { Step("a step that attaches the byte 22 with no name") }),
                "Feature B", registry, new ScenarioContainer(), hooks));

            var recorded = ReportAccumulator.Drain();
            var first = recorded[0].Steps.Single().Attachments.Single();
            var second = recorded[1].Steps.Single().Attachments.Single();
            Assert.AreNotEqual(first.Path, second.Path);
            CollectionAssert.AreEqual(new byte[] { 11 }, File.ReadAllBytes(first.Path), "the first feature's file must not be overwritten");
            CollectionAssert.AreEqual(new byte[] { 22 }, File.ReadAllBytes(second.Path));
        }

        [Test]
        public void RunAfterFeatureAndRecord_TwoFeaturesForcedBackstops_DoNotOverwriteEachOthersAttachments()
        {
            CountingAttachingThenThrowingAfterFeatureHook.Next = 31;
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(CountingAttachingThenThrowingAfterFeatureHook)
                .GetMethod(nameof(CountingAttachingThenThrowingAfterFeatureHook.After)));
            foreach (var name in new[] { "FA", "FB" })
            {
                var feature = new PickleFeatureRun(name, GetType().Assembly);
                feature.SetScheduledCount(2);
                RunToEnd(ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), name,
                    Registry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature));
            }
            ReportAccumulator.Drain();

            for (var i = 0; i < 2; i++)
            {
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Pickle: \\[AfterFeature\\].*failed for feature 'F[AB]'"));
                LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("InvalidOperationException: after boom"));
            }
            ScenarioRunner.RunPendingAfterFeatures();

            var attachments = ReportAccumulator.Drain().Select(r => r.Attachments.Single()).ToList();
            Assert.AreEqual(2, attachments.Count);
            Assert.AreNotEqual(attachments[0].Path, attachments[1].Path);
            CollectionAssert.AreEquivalent(new byte[] { 31, 32 },
                attachments.Select(a => File.ReadAllBytes(a.Path).Single()).ToArray(),
                "each forced backstop's file must still hold its own bytes");
        }

        [Test]
        public void Attach_FromABeforeStepHookThatThenFails_LandsOnThatStepsResult()
        {
            var hooks = new HookRegistry();
            hooks.AddBeforeStep(typeof(AttachingThenThrowingBeforeStepHook).GetMethod(nameof(AttachingThenThrowingBeforeStepHook.Before)));
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            ReportAccumulator.Drain();

            Assert.Throws<InvalidOperationException>(() =>
                RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks)));

            var step = ReportAccumulator.Drain().Single().Steps.Single();
            Assert.AreEqual(PickleStepStatus.Failed, step.Status);
            Assert.AreEqual("before-step", step.Attachments.Single().Name);
        }

        [Test]
        public void Attach_FromAnAfterStepHook_OnAPassingStep_LandsOnThatStepsResult()
        {
            // The PickleStepResult is constructed before [AfterStep] hooks run; this pins that it holds the same
            // Attachments list those hooks still add to, so their attachments are not lost.
            var hooks = new HookRegistry();
            hooks.AddAfterStep(typeof(AttachingAfterStepHook).GetMethod(nameof(AttachingAfterStepHook.After)));
            var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one") });
            ReportAccumulator.Drain();

            RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), new ScenarioContainer(), hooks));

            var step = ReportAccumulator.Drain().Single().Steps.Single();
            Assert.AreEqual(PickleStepStatus.Passed, step.Status);
            Assert.AreEqual("after-step", step.Attachments.Single().Name);
        }
    }
}
