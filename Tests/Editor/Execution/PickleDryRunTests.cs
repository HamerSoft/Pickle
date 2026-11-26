using System;
using System.IO;
using System.Linq;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;
using UnityEditor.Compilation;
using Assembly = System.Reflection.Assembly;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    class DryRunMarker { } // the test assembly, used as PickleDryRun.Run's target - no [GherkinSuite] needed, Run takes the assembly directly.

    public class PickleDryRunTests
    {
        // Tests/Editor/Fixtures/SimpleFeature.feature and MalformedFeature.feature live permanently under this
        // same test assembly's folder (no asmdef/asmref of their own, so FeatureFileLocator.FindFeatureFiles sweeps
        // them up too) and are deliberately not step-bound - other fixtures rely on exactly that. A dry run over
        // this whole assembly therefore always reports some baseline noise unrelated to what any one test writes,
        // so assertions below key on this test's own Feature/file name (unique per test via WriteTempFeature's
        // GUID), the same filtering style GherkinSuiteAttributeTests already uses against this same assembly.
        [Test]
        public void Run_EveryStepMatches_ReportsSuccess()
        {
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: F\n  Scenario: S\n    Given step one\n");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsFalse(report.Failures.Any(f => f.FeatureName == "F" && f.ScenarioName == "S"));
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_AnUnboundStep_ReportsAnUndefinedFailure_WithASnippet()
        {
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: F\n  Scenario: S\n    Given a step nobody will ever define\n");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsFalse(report.Success);
                var failure = report.Failures.Single(f => f.FeatureName == "F" && f.ScenarioName == "S");
                Assert.IsInstanceOf<PickleMissingStepException>(failure.Exception);
                StringAssert.Contains("[Given(", ((PickleMissingStepException)failure.Exception).Snippet);
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_AMalformedFeatureFile_ReportsAFeatureLevelFailure_WithNoScenarioOrStepText()
        {
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly, "not a valid feature file at all {{{");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsFalse(report.Success);
                var expectedName = Path.GetFileNameWithoutExtension(path);
                var failure = report.Failures.Single(f => f.FeatureName == expectedName);
                Assert.IsNull(failure.ScenarioName);
                Assert.IsNull(failure.StepText);
                Assert.IsInstanceOf<PickleParseException>(failure.Exception);
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_AMalformedFeatureFile_StillReportsOtherFeatureFilesInTheSameAssembly()
        {
            var malformed = WriteTempFeature(typeof(DryRunMarker).Assembly, "not a valid feature file at all {{{");
            var valid = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: G\n  Scenario: S\n    Given a different step nobody will ever define\n");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsTrue(report.Failures.Any(f => f.ScenarioName == null), "the malformed file's own failure");
                Assert.IsTrue(report.Failures.Any(f => f.FeatureName == "G"), "a later, valid file must still be processed");
            }
            finally { DeleteTempFeature(malformed); DeleteTempFeature(valid); }
        }

        [Test]
        public void Run_AScenarioOutlineWithAnUndefinedStepInEveryRow_ReportsEachRowUnderItsOwnDistinctName()
        {
            var featureName = "Outline " + Guid.NewGuid().ToString("N");
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
                $"Feature: {featureName}\n" +
                "  Scenario Outline: Eats <count> pickles\n" +
                "    Given an undefined outline step eating <count> pickles\n" +
                "    Examples:\n" +
                "      | count |\n" +
                "      | 1     |\n" +
                "      | 2     |\n" +
                "      | 3     |\n");
            try
            {
                var failures = PickleDryRun.Run(typeof(DryRunMarker).Assembly).Failures
                    .Where(f => f.FeatureName == featureName).ToList();
                Assert.AreEqual(3, failures.Count);
                CollectionAssert.AllItemsAreUnique(failures.Select(f => f.ScenarioName).ToList(),
                    "each Examples row must be identifiable by its own per-row scenario name");
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_NeverExecutesTheStepsOwnMethod()
        {
            RecordingSteps.Calls.Clear();
            var path = WriteTempFeature(typeof(RecordingSteps).Assembly, "Feature: F\n  Scenario: S\n    Given step one\n");
            try
            {
                PickleDryRun.Run(typeof(RecordingSteps).Assembly);
                CollectionAssert.IsEmpty(RecordingSteps.Calls);
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void RunAll_AggregatesEveryAssemblyCarryingAGherkinSuiteMarker()
        {
            // GherkinSuiteAttributeTests.cs declares `[GherkinSuite] abstract class MarkerForTest { }` directly in
            // this same test assembly - RunAll's reflection (IsDefined(..., inherit: false)) finds it there without
            // being told which assembly to look in, so the temp feature below is enough on its own.
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: F\n  Scenario: S\n    Given a step nobody will ever define\n");
            try
            {
                var report = PickleDryRun.RunAll();
                Assert.IsFalse(report.Success);
                Assert.IsTrue(report.Failures.Any(f => f.FeatureName == "F"));
            }
            finally { DeleteTempFeature(path); }
        }

        static string WriteTempFeature(Assembly assembly, string content)
        {
            var asmdefPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.GetName().Name);
            var folder = Path.GetFullPath(Path.GetDirectoryName(asmdefPath));
            var path = Path.Combine(folder, Guid.NewGuid() + ".feature");
            File.WriteAllText(path, content);
            return path;
        }

        static void DeleteTempFeature(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
