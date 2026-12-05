using HamerSoft.Pickle.Editor.Execution;
using Unity.Pipeline.Commands;

namespace HamerSoft.Pickle.Editor.Pipeline
{
    public static class PickleDryRunCommand
    {
        [CliCommand("pickle_dry_run",
            "Checks every Pickle .feature step resolves to a step definition, without running any scenario",
            MainThreadRequired = true)]
        public static string Run() => PickleDryRunReportFormatter.FormatReport(PickleDryRun.RunAll());
    }
}
