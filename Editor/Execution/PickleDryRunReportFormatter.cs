using System.Linq;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Pure text formatting for <see cref="PickleDryRun"/> results, kept free of any Unity Console calls so the
    /// wording can be unit-tested and reused by both the <c>Tools</c> menu item and the CLI.
    /// </summary>
    public static class PickleDryRunReportFormatter
    {
        public const string SuccessMessage = "Pickle dry run: every step resolves to a binding.";

        public static string FormatFailure(PickleDryRunFailure failure)
        {
            return failure.ScenarioName == null
                ? $"Pickle dry run: {failure.FeatureName} failed to parse - {failure.Exception.Message}"
                : $"Pickle dry run: {failure.FeatureName} / {failure.ScenarioName} / \"{failure.StepText}\" - {failure.Exception.Message}";
        }

        public static string FormatReport(PickleDryRunReport report)
        {
            return report.Success
                ? SuccessMessage
                : string.Join("\n", report.Failures.Select(FormatFailure));
        }
    }
}
