using HamerSoft.Pickle.Editor.Execution;
using UnityEditor;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// <c>Tools/HamerSoft/Pickle/Dry Run</c>: runs <see cref="PickleDryRun.RunAll"/> over every loaded test
    /// assembly and prints a pass/fail summary to the Console - the project's existing
    /// <see cref="Debug.LogError"/>-for-visibility precedent, rather than opening a new window.
    /// </summary>
    public static class DryRunMenu
    {
        [MenuItem("Tools/HamerSoft/Pickle/Dry Run")]
        private static void RunDryRunFromMenu()
        {
            var report = PickleDryRun.RunAll();
            if (report.Success)
            {
                Debug.Log("Pickle dry run: every step resolves to a binding.");
                return;
            }

            foreach (var f in report.Failures)
                Debug.LogError(f.ScenarioName == null
                    ? $"Pickle dry run: {f.FeatureName} failed to parse - {f.Exception.Message}"
                    : $"Pickle dry run: {f.FeatureName} / {f.ScenarioName} / \"{f.StepText}\" - {f.Exception.Message}");
        }
    }
}
