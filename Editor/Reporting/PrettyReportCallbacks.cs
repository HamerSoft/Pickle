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

        /// <summary>
        /// The HTML report's fixed location: "&lt;project&gt;/Logs/pickle-report.html", alongside <see cref="ReportPath"/>.
        /// </summary>
        private static readonly string HtmlReportPath =
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.html"));

        /// <summary>
        /// The Cucumber Messages (NDJSON) report's fixed location: "&lt;project&gt;/Logs/pickle-report.ndjson",
        /// alongside <see cref="ReportPath"/> and <see cref="HtmlReportPath"/>.
        /// </summary>
        private static readonly string CucumberMessagesReportPath =
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.ndjson"));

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
            public void RunStarted(ITestAdaptor testsToRun)
            {
                ComputeScheduledFeatureCounts(testsToRun);
                // Every Pickle feature discovered for this run already exists by now (test discovery runs
                // before RunStarted), so every participating assembly's HookRegistry is already buildable here.
                ScenarioRunner.RunBeforeTestRun();
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                // A scenario abandoned by the run's last test (e.g. a timeout) is finished off and recorded now,
                // into this run's report, instead of lingering until some later run.
                ScenarioRunner.RunPendingCleanup();
                // A feature whose BeforeFeature ran but whose remaining scenarios never got the chance to finish
                // normally (filtered out, or the run was stopped) still needs its AfterFeature.
                ScenarioRunner.RunPendingAfterFeatures();
                // Innermost finishes first: any abandoned scenario's own AfterScenario/AfterFeature above still
                // run before the whole-run AfterTestRun does.
                ScenarioRunner.RunAfterTestRun();
                var drained = ReportAccumulator.Drain();
                PrettyReportWriter.WriteToFile(drained, ReportPath);
                HtmlReportWriter.WriteToFile(drained, HtmlReportPath);
                CucumberMessagesReportWriter.WriteToFile(drained, CucumberMessagesReportPath);
            }

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
                // Finish off this test's scenario straight away if it was abandoned (e.g. a timeout).
                ScenarioRunner.RunPendingCleanupFor(result?.Test?.FullName);

                // A feature's suite node finishing (bracketing exactly its actually-selected children, filter-correct
                // by construction - verified empirically, see the spec's Addendum) is the earliest point we can know
                // "every scenario of this feature that was ever going to run has now finished" - catch any feature
                // still pending (because a filter made the normal path's ScheduledCount wrong) right here, instead of
                // only at the very end of the whole run.
                if (result?.Test?.IsSuite == true && PickleFeatureRun.FeatureSuitesByFullName.ContainsKey(result.Test.FullName))
                    ScenarioRunner.RunPendingAfterFeatures();
            }
        }

        /// <summary>
        /// Walks the test tree Unity hands <see cref="ICallbacks.RunStarted"/> and sets each scheduled
        /// <see cref="PickleFeatureRun"/>'s <see cref="PickleFeatureRun.ScheduledCount"/> to the number of its own
        /// scenario tests present in it. <c>testsToRun</c> here is actually Unity's <i>full, unfiltered</i> loaded
        /// test tree (per <see cref="ICallbacks.RunStarted"/>'s own doc, confirmed against
        /// <c>EditModeRunner.cs</c>) - not the filtered subset this was originally written assuming - so
        /// <see cref="PickleFeatureRun.ScheduledCount"/> is only correct for a genuinely unfiltered run. It remains
        /// the preferred path there (the only one able to let a multi-frame <c>AfterFeature</c> hook wait across
        /// real frames); under any real filter it stays wrong (too high), and <see cref="Callbacks.TestFinished"/>'s
        /// suite-level check catches the resulting still-pending <c>AfterFeature</c> instead, promptly and
        /// filter-correctly. See the spec's "Addendum (post-implementation correction)" for the full story.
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
