using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>The outcome status of a single resolved Gherkin step.</summary>
    public enum PickleStepStatus { Passed, Failed, Skipped, Undefined }

    /// <summary>The outcome of running a single resolved Gherkin step.</summary>
    public readonly struct PickleStepResult
    {
        public PickleStepResult(string stepText, PickleStepStatus status, string failureMessage,
            IReadOnlyList<PickleAttachment> attachments = null)
        {
            StepText = stepText;
            Status = status;
            FailureMessage = failureMessage;
            Attachments = attachments ?? Array.Empty<PickleAttachment>();
        }

        /// <summary>The step's rendered text, e.g. "the player is standing next to a gold coin".</summary>
        public string StepText { get; }

        /// <summary>The step's outcome status.</summary>
        public PickleStepStatus Status { get; }

        /// <summary>Whether the step passed. Derived from <see cref="Status"/>.</summary>
        public bool Passed => Status == PickleStepStatus.Passed;

        /// <summary>The failure message, when the step did not pass; otherwise <c>null</c>.</summary>
        public string FailureMessage { get; }

        /// <summary>Every attachment recorded by this step's own <c>Attach()</c> calls, in order. Empty, never <c>null</c>.</summary>
        public IReadOnlyList<PickleAttachment> Attachments { get; }
    }
}
