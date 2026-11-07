namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Toggle for Pickle's own scenario/step diagnostic logging (see <see cref="ScenarioRunner"/>). Off by
    /// default - it would otherwise double up on every normal test run's own pass/fail output.
    /// </summary>
    public static class PickleDiagnostics
    {
        public static bool Enabled { get; set; }
    }
}
