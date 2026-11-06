namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>The outcome of running a single resolved Gherkin step.</summary>
    public readonly struct PickleStepResult
    {
        public PickleStepResult(string StepText, bool Passed, string FailureMessage)
        {
            this.StepText = StepText;
            this.Passed = Passed;
            this.FailureMessage = FailureMessage;
        }

        /// <summary>The step's rendered text, e.g. "the player is standing next to a gold coin".</summary>
        public string StepText { get; }

        /// <summary>Whether the step passed.</summary>
        public bool Passed { get; }

        /// <summary>The failure message, when <see cref="Passed"/> is <c>false</c>; otherwise <c>null</c>.</summary>
        public string FailureMessage { get; }
    }
}
