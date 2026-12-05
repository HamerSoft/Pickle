using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class PickleDryRunReportFormatterTests
    {
        [Test]
        public void FormatFailure_ParseFailure_ScenarioNameNull_FormatsAsFailedToParse()
        {
            var failure = new PickleDryRunFailure("F", null, null, new Exception("boom"));
            Assert.AreEqual("Pickle dry run: F failed to parse - boom", PickleDryRunReportFormatter.FormatFailure(failure));
        }

        [Test]
        public void FormatFailure_StepFailure_FormatsFeatureScenarioStepAndMessage()
        {
            var failure = new PickleDryRunFailure("F", "S", "a step", new Exception("boom"));
            Assert.AreEqual("Pickle dry run: F / S / \"a step\" - boom", PickleDryRunReportFormatter.FormatFailure(failure));
        }

        [Test]
        public void FormatReport_Success_ReturnsSuccessMessage()
        {
            var report = new PickleDryRunReport(true, new List<PickleDryRunFailure>());
            Assert.AreEqual(PickleDryRunReportFormatter.SuccessMessage, PickleDryRunReportFormatter.FormatReport(report));
        }

        [Test]
        public void FormatReport_WithFailures_JoinsFormattedFailureLines()
        {
            var failures = new List<PickleDryRunFailure> { new("F", "S", "a step", new Exception("boom")) };
            var report = new PickleDryRunReport(false, failures);
            Assert.AreEqual(PickleDryRunReportFormatter.FormatFailure(failures[0]), PickleDryRunReportFormatter.FormatReport(report));
        }
    }
}
