using System;
using System.Collections.Generic;
using System.IO;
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
        public bool IsSuite => true;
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
        }

        [TearDown]
        public void TearDown() => PickleFeatureRun.FeatureSuitesByFullName.Clear();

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
            // RunFinished's own ReportAccumulator.Drain() (for PrettyReportWriter.WriteToFile) already consumed
            // and cleared the forced AfterFeature's recorded result by the time this line runs, so re-draining
            // the accumulator here would trivially be empty - the only observable trace of it left is the report
            // file RunFinished just wrote, which is checked instead.
            var reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.txt"));
            StringAssert.Contains("[AfterFeature, forced at run end]", File.ReadAllText(reportPath));
        }
    }
}
