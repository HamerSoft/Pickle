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
    [InitializeOnLoad]
    internal static class PrettyReportCallbacks
    {
        /// <summary>
        /// The report's fixed location: "&lt;project&gt;/Logs/pickle-report.txt", next to Unity's own editor log.
        /// </summary>
        internal static readonly string ReportPath =
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.txt"));

        static PrettyReportCallbacks()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
        }

        private class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun)
            {
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                // A scenario abandoned by the run's last test (e.g. a timeout) is finished off and recorded now,
                // into this run's report, instead of lingering until some later run.
                ScenarioRunner.RunPendingCleanup();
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
    }
}
