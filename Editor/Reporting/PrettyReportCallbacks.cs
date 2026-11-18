using System.IO;
using HamerSoft.Pickle.Editor.Execution;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>
    /// Thin Unity Editor glue: registers with the Test Runner so that whenever a test run finishes,
    /// whatever Pickle scenario results have piled up in <see cref="ReportAccumulator"/> get drained
    /// and written out as a pretty-text report.
    /// </summary>
    internal static class PrettyReportCallbacks
    {
        /// <summary>
        /// The report's fixed location: "&lt;project&gt;/Logs/pickle-report.txt", next to Unity's own editor log.
        /// </summary>
        private static readonly string ReportPath =
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.txt"));

        // CreateInstance<TestRunnerApi>() is main-thread-only. A static constructor's own thread is no longer
        // guaranteed to be the main thread under CoreCLR (see docs/CORECLR_SUPPORT.md topic #2), so this avoids
        // static-constructor timing entirely: Unity invokes an [InitializeOnLoadMethod] directly, on the main
        // thread, once per domain load (including the reloads around entering/exiting Play Mode) - no static
        // field mutation, no deferred-callback race.
        [InitializeOnLoadMethod]
        private static void RegisterCallbacks()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
        }

        internal class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) => ComputeScheduledFeatureCounts(testsToRun);

            public void RunFinished(ITestResultAdaptor result)
            {
                // A scenario abandoned by the run's last test (e.g. a timeout) is finished off and recorded now,
                // into this run's report, instead of lingering until some later run.
                ScenarioRunner.RunPendingCleanup();
                // A feature whose BeforeFeature ran but whose remaining scenarios never got the chance to finish
                // normally (filtered out, or the run was stopped) still needs its AfterFeature.
                ScenarioRunner.RunPendingAfterFeatures();
                PrettyReportWriter.WriteToFile(ReportAccumulator.Drain(), ReportPath);
            }

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
                // Finish off this test's scenario straight away if it was abandoned (e.g. a timeout).
                ScenarioRunner.RunPendingCleanupFor(result?.Test?.FullName);
            }
        }

        /// <summary>
        /// Walks the (already filtered, by NUnit category/assembly/etc.) test tree Unity is about to run and sets
        /// each scheduled <see cref="PickleFeatureRun"/>'s <see cref="PickleFeatureRun.ScheduledCount"/> to the
        /// number of its own scenario tests actually present in that tree - so a feature run as a filtered subset
        /// still gets exactly one BeforeFeature/AfterFeature pair, not zero and not a guess.
        /// </summary>
        private static void ComputeScheduledFeatureCounts(ITestAdaptor node)
        {
            if (PickleFeatureRun.FeatureSuitesByFullName.TryGetValue(node.FullName, out var run))
            {
                var scheduled = 0;
                foreach (var child in node.Children)
                    if (run.ScenarioTestNames.Contains(child.FullName))
                        scheduled++;
                run.SetScheduledCount(scheduled);
            }

            foreach (var child in node.Children)
                ComputeScheduledFeatureCounts(child);
        }
    }
}
