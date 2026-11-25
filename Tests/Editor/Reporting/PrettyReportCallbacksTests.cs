using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Reporting;
using HamerSoft.Pickle.Tests.Editor.Execution; // ExplicitFeatureHooks, from Task 4's ScenarioRunnerTests.cs
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    /// <summary>Minimal ITestAdaptor fake: only FullName/Children/IsSuite matter to RunStarted's tree walk.</summary>
    class FakeTestAdaptor : ITestAdaptor
    {
        public string FullName { get; set; }
        public IEnumerable<ITestAdaptor> Children { get; set; } = Array.Empty<ITestAdaptor>();
        public bool IsSuite { get; set; } = true;
        public bool HasChildren => true;
        public string Id => throw new NotImplementedException();
        public string Name => throw new NotImplementedException();
        public int TestCaseCount => throw new NotImplementedException();
        public ITestAdaptor Parent => throw new NotImplementedException();
        public int TestCaseTimeout => throw new NotImplementedException();
        public ITypeInfo TypeInfo => throw new NotImplementedException();
        public IMethodInfo Method => throw new NotImplementedException();

        // Present on the CoreCLR-era com.unity.test-framework package (not on the Mono-era one this package also
        // targets) - implementing it unconditionally is harmless either way since it is not required by every
        // ITestAdaptor version, only satisfied when the interface declares it.
        public object[] Arguments => throw new NotImplementedException();
        public string[] Categories => throw new NotImplementedException();
        public bool IsTestAssembly => throw new NotImplementedException();

        // Unqualified "RunState" is ambiguous here: NUnit.Framework.Interfaces (ITestAdaptor's own namespace,
        // imported for ITypeInfo/IMethodInfo) and UnityEditor.TestTools.TestRunner.Api (this file's own namespace)
        // each declare a type named RunState - only the latter is the interface member's actual type.
        public UnityEditor.TestTools.TestRunner.Api.RunState RunState => throw new NotImplementedException();
        public string Description => throw new NotImplementedException();
        public string SkipReason => throw new NotImplementedException();
        public string ParentId => throw new NotImplementedException();
        public string ParentFullName => throw new NotImplementedException();
        public string UniqueName => throw new NotImplementedException();
        public string ParentUniqueName => throw new NotImplementedException();
        public int ChildIndex => throw new NotImplementedException();
        public TestMode TestMode => throw new NotImplementedException();
    }

    /// <summary>Minimal ITestResultAdaptor fake: only Test matters to TestFinished's suite-node check.</summary>
    class FakeTestResultAdaptor : ITestResultAdaptor
    {
        public ITestAdaptor Test { get; set; }
        public string Name => throw new NotImplementedException();
        public string FullName => throw new NotImplementedException();
        public string ResultState => throw new NotImplementedException();

        // Unqualified "TestStatus" is ambiguous here: NUnit.Framework.Interfaces (imported for ITestAdaptor's own
        // TypeInfo/Method members) and UnityEditor.TestTools.TestRunner.Api each declare a type named TestStatus -
        // only the latter is the interface member's actual type.
        public UnityEditor.TestTools.TestRunner.Api.TestStatus TestStatus => throw new NotImplementedException();
        public double Duration => throw new NotImplementedException();
        public DateTime StartTime => throw new NotImplementedException();
        public DateTime EndTime => throw new NotImplementedException();
        public string Message => throw new NotImplementedException();
        public string StackTrace => throw new NotImplementedException();
        public int AssertCount => throw new NotImplementedException();
        public int FailCount => throw new NotImplementedException();
        public int PassCount => throw new NotImplementedException();
        public int SkipCount => throw new NotImplementedException();
        public int InconclusiveCount => throw new NotImplementedException();
        public bool HasChildren => throw new NotImplementedException();
        public IEnumerable<ITestResultAdaptor> Children => throw new NotImplementedException();
        public string Output => throw new NotImplementedException();
        public TNode ToXml() => throw new NotImplementedException();
    }

    // Constructor-injects RunContainer, the same way every other Pickle hook class resolves a dependency
    // (ContextRecordingHooks/MixedScopeHooks for IStepContext) - hook methods themselves are always invoked with
    // zero arguments (CoroutineRunner.Invoke(method, instance, null)), never a method parameter.
    class ExplicitRunHooks
    {
        public static List<string> Calls = new();
        private readonly RunContainer _run;
        public ExplicitRunHooks(RunContainer run) => _run = run;
        public void RecordingBefore()
        {
            Calls.Add("before");
            _run.Register(new StateHoldingSingleton { Value = 7 });
        }
        public void RecordingAfter() => Calls.Add("after");
        public IEnumerator NeverFinishingBefore() { Calls.Add("never-start"); while (true) yield return null; }
    }

    class StateHoldingSingleton { public int Value; }

    public class PrettyReportCallbacksTests
    {
        [SetUp]
        public void SetUp()
        {
            // Flush any feature left pending by an earlier test (in this fixture or ScenarioRunnerTests) -
            // otherwise RunFinished's own RunPendingAfterFeatures() call below would also sweep up that stale
            // entry and double-fire its AfterFeature hook.
            ScenarioRunner.RunPendingCleanup();
            ScenarioRunner.RunPendingAfterFeatures();
            ReportAccumulator.Drain();
            ExplicitFeatureHooks.Calls.Clear();
            ExplicitRunHooks.Calls.Clear();
            // PickleFeatureRun.For caches one HookRegistry per assembly for the whole run (ADR: that cache is
            // deliberately not per-feature) - several tests below call feature.Hooks.AddBeforeTestRun directly
            // (they must, to exercise the real KnownHookRegistries() path), which would otherwise accumulate
            // hook registrations from every earlier test sharing this same test assembly. Reset before each test.
            ClearPickleFeatureRunCache();
        }

        [TearDown]
        public void TearDown() => PickleFeatureRun.FeatureSuitesByFullName.Clear();

        static void ClearPickleFeatureRunCache()
        {
            var cache = (System.Collections.IDictionary)typeof(PickleFeatureRun)
                .GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)
                .GetValue(null);
            cache.Clear();
        }

        [Test]
        public void RunStarted_SetsScheduledCount_ToOnlyTheScenarioTestsPresentInTheFilteredTree()
        {
            var run = new PickleFeatureRun("F", GetType().Assembly);
            run.ScenarioTestNames.Add("Suite.F.One");
            run.ScenarioTestNames.Add("Suite.F.Two");
            run.ScenarioTestNames.Add("Suite.F.Three"); // filtered out below - must not count
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = run;

            var filteredTree = new FakeTestAdaptor
            {
                FullName = "root",
                Children = new ITestAdaptor[]
                {
                    new FakeTestAdaptor
                    {
                        FullName = "Suite.F",
                        Children = new ITestAdaptor[]
                        {
                            new FakeTestAdaptor { FullName = "Suite.F.One" },
                            new FakeTestAdaptor { FullName = "Suite.F.Two" },
                        }
                    }
                }
            };

            new PrettyReportCallbacks.Callbacks().RunStarted(filteredTree);

            Assert.AreEqual(2, run.ScheduledCount);
        }

        [Test]
        public void RunFinished_ForcesAStillPendingAfterFeature()
        {
            // Genuinely register "pending" the only way production code does: run one scenario (zero steps -
            // trivially passes) of a two-scenario feature through ScenarioRunner.Run itself. BeforeFeature fires
            // and registers the feature as pending; the second scenario never runs, so AfterFeature never fires
            // on the normal path.
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2);
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
            ExplicitFeatureHooks.Calls.Clear();

            var e = ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                new StepRegistry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature);
            while (e.MoveNext()) { }
            ReportAccumulator.Drain();
            Assert.IsEmpty(ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet - only one of two scheduled scenarios ran");

            new PrettyReportCallbacks.Callbacks().RunFinished(null); // RunFinished never reads its argument today

            Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
            // RecordingAfterFeature never fails, so there is nothing genuine to report: RunFinished's forced
            // AfterFeature must not leave a fake "ran fine, nothing to say" entry in the report it just wrote.
            var reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.txt"));
            StringAssert.DoesNotContain("[AfterFeature, forced]", File.ReadAllText(reportPath));
        }

        [Test]
        public void TestFinished_ForASuiteNode_ForcesAStillPendingAfterFeature()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            feature.SetScheduledCount(2); // wrong on purpose - simulates what RunStarted's unfiltered count would set
            var hooks = new HookRegistry();
            hooks.AddAfterFeature(typeof(ExplicitFeatureHooks).GetMethod(nameof(ExplicitFeatureHooks.RecordingAfterFeature)));
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
            ExplicitFeatureHooks.Calls.Clear();

            // Only one of the feature's two "scheduled" scenarios actually runs (simulating a filtered run) -
            // the normal in-Run() path's MarkScenarioFinished() check never becomes true.
            var e = ScenarioRunner.Run(new PickleScenarioCase("one", Array.Empty<PickleStep>()), "F",
                new StepRegistry(), new ScenarioContainer(feature.FeatureContainer), hooks, feature);
            while (e.MoveNext()) { }
            ReportAccumulator.Drain();
            Assert.IsEmpty(ExplicitFeatureHooks.Calls, "sanity: AfterFeature has not run yet via the normal path");

            var suiteNode = new FakeTestAdaptor { FullName = "Suite.F", IsSuite = true };
            new PrettyReportCallbacks.Callbacks().TestFinished(new FakeTestResultAdaptor { Test = suiteNode });

            Assert.AreEqual(new[] { "after-feature" }, ExplicitFeatureHooks.Calls);
        }

        [Test]
        public void TestFinished_ForALeafNode_OrAnUnknownSuite_DoesNotForceAnything()
        {
            var leaf = new FakeTestAdaptor { FullName = "Suite.F.One", IsSuite = false };
            var unknownSuite = new FakeTestAdaptor { FullName = "Suite.NotAFeature", IsSuite = true };

            Assert.DoesNotThrow(() => new PrettyReportCallbacks.Callbacks().TestFinished(new FakeTestResultAdaptor { Test = leaf }));
            Assert.DoesNotThrow(() => new PrettyReportCallbacks.Callbacks().TestFinished(new FakeTestResultAdaptor { Test = unknownSuite }));
        }

        [Test]
        public void RunStarted_RunsEveryKnownRegistrysBeforeTestRunHooks_Once()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
            feature.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
            ExplicitRunHooks.Calls.Clear();

            new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

            Assert.AreEqual(new[] { "before" }, ExplicitRunHooks.Calls);
        }

        [Test]
        public void RunFinished_RunsEveryKnownRegistrysAfterTestRunHooks()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
            feature.Hooks.AddAfterTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingAfter)));
            ExplicitRunHooks.Calls.Clear();

            new PrettyReportCallbacks.Callbacks().RunFinished(null);

            Assert.AreEqual(new[] { "after" }, ExplicitRunHooks.Calls);
        }

        [Test]
        public void RunContainer_StateRegisteredInBeforeTestRun_IsVisibleToAFeaturesContainer()
        {
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
            feature.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));

            new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

            Assert.IsTrue(feature.FeatureContainer.TryResolve(typeof(StateHoldingSingleton), out var registered));
            Assert.AreEqual(7, ((StateHoldingSingleton)registered).Value);
        }

        [Test]
        public void RunStarted_TwoFeaturesSharingOneHookRegistry_RunsBeforeTestRunOnlyOnce()
        {
            // A and B are both backed by GetType().Assembly, so PickleFeatureRun.For caches one shared
            // HookRegistry for both - the KnownHookRegistries().Distinct() dedup must fire it once, not twice.
            var featureA = new PickleFeatureRun("A", GetType().Assembly);
            var featureB = new PickleFeatureRun("B", GetType().Assembly);
            PickleFeatureRun.FeatureSuitesByFullName["Suite.A"] = featureA;
            PickleFeatureRun.FeatureSuitesByFullName["Suite.B"] = featureB;
            featureA.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
            ExplicitRunHooks.Calls.Clear();

            new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

            Assert.AreEqual(new[] { "before" }, ExplicitRunHooks.Calls,
                "A and B share one HookRegistry for this assembly - must fire once, not twice");
        }

        [Test]
        public void RunStarted_TwoDifferentAssembliesHookRegistries_EachFireTheirOwnBeforeTestRunOnce()
        {
            // Review Focus: "once per run" means once per participating assembly's own HookRegistry, not a
            // single global firing shared across every assembly in the run - this is the case that would catch
            // a wrong implementation that dedups by something other than registry identity (e.g. a single
            // process-wide "already ran" bool).
            var featureInThisAssembly = new PickleFeatureRun("A", GetType().Assembly);
            var featureInPickleAssembly = new PickleFeatureRun("B", typeof(HookRegistry).Assembly);
            PickleFeatureRun.FeatureSuitesByFullName["Suite.A"] = featureInThisAssembly;
            PickleFeatureRun.FeatureSuitesByFullName["Suite.B"] = featureInPickleAssembly;
            featureInThisAssembly.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
            featureInPickleAssembly.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.RecordingBefore)));
            ExplicitRunHooks.Calls.Clear();

            new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

            Assert.AreEqual(new[] { "before", "before" }, ExplicitRunHooks.Calls,
                "two genuinely different assemblies' HookRegistries each fire their own [BeforeTestRun] once - not a single global firing");
        }

        [Test]
        public void RunStarted_ABeforeTestRunHookThatNeverFinishes_IsCutShort_AndRecordsIt()
        {
            // Review Focus: RunStarted/RunFinished are synchronous void callbacks with no live coroutine pump -
            // a [BeforeTestRun] hook that returns IEnumerator and waits on real frames is always bounded, never
            // given them, mirroring the existing AfterFeature backstop's own cut-short handling.
            var feature = new PickleFeatureRun("F", GetType().Assembly);
            PickleFeatureRun.FeatureSuitesByFullName["Suite.F"] = feature;
            feature.Hooks.AddBeforeTestRun(typeof(ExplicitRunHooks).GetMethod(nameof(ExplicitRunHooks.NeverFinishingBefore)));

            // The cut-short path logs this deliberately (so it's visible without digging through pickle-report.txt).
            // LogAssert fully qualified - this file's own TestMode/RunState/TestStatus already collide between
            // UnityEditor.TestTools.TestRunner.Api and UnityEngine.TestTools, so no blanket `using` for the latter.
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("\\[BeforeTestRun\\] was cut short"));
            new PrettyReportCallbacks.Callbacks().RunStarted(new FakeTestAdaptor { FullName = "root" });

            var recorded = ReportAccumulator.Drain().Single(r => r.ScenarioTestName == "[BeforeTestRun]");
            Assert.IsFalse(recorded.Passed);
        }
    }
}
