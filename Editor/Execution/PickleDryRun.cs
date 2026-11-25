using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Walks every <c>.feature</c> file/scenario/step in <paramref name="testAssembly"/> and matches each step's
    /// text against <paramref name="testAssembly"/>'s step registry, with zero scenario execution, zero hooks, and
    /// zero NUnit test construction - just a step-binding check. Reuses <see cref="PickleFeatureRun.For"/>'s
    /// cached registry build rather than scanning the assembly a second time.
    /// </summary>
    public static class PickleDryRun
    {
        /// <summary>
        /// Discovers every loaded, non-dynamic assembly carrying a <see cref="GherkinSuiteAttribute"/> marker type
        /// and aggregates <see cref="Run"/> across all of them into one combined report. The single entry point
        /// both the <c>Tools</c> menu item and a CI script's <c>-executeMethod</c> call use - Unity's
        /// <c>-executeMethod</c> has no way to pass a <see cref="Assembly"/> from the command line, so the
        /// CI-facing method must be parameterless.
        /// </summary>
        public static PickleDryRunReport RunAll()
        {
            var failures = new List<PickleDryRunFailure>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException) { continue; }
                if (!types.Any(t => t.IsDefined(typeof(GherkinSuiteAttribute), inherit: false)))
                    continue;
                failures.AddRange(Run(assembly).Failures);
            }
            return new PickleDryRunReport(failures.Count == 0, failures);
        }

        public static PickleDryRunReport Run(Assembly testAssembly)
        {
            var registry = PickleFeatureRun.For(testAssembly).Steps;
            var failures = new List<PickleDryRunFailure>();

            foreach (var path in FeatureFileLocator.FindFeatureFiles(testAssembly))
            {
                PickleFeature feature;
                try { feature = GherkinDocumentLoader.Load(path); }
                catch (PickleParseException e)
                {
                    failures.Add(new PickleDryRunFailure(Path.GetFileNameWithoutExtension(path), null, null, e));
                    continue;
                }

                foreach (var scenario in feature.Scenarios)
                foreach (var scenarioCase in ScenarioStepListBuilder.Build(feature, scenario))
                foreach (var step in scenarioCase.Steps)
                {
                    try { registry.Match(step.Text); }
                    catch (Exception e)
                    {
                        if (e is PickleMissingStepException missing)
                            missing.Snippet = MissingStepSnippetGenerator.Generate(step.Keyword, step.Text);
                        failures.Add(new PickleDryRunFailure(feature.Name, scenarioCase.TestName, step.Text, e));
                    }
                }
            }

            return new PickleDryRunReport(failures.Count == 0, failures);
        }
    }

    public readonly struct PickleDryRunReport
    {
        public PickleDryRunReport(bool success, IReadOnlyList<PickleDryRunFailure> failures)
        {
            Success = success;
            Failures = failures;
        }

        public bool Success { get; }
        public IReadOnlyList<PickleDryRunFailure> Failures { get; }
    }

    public readonly struct PickleDryRunFailure
    {
        public PickleDryRunFailure(string featureName, string scenarioName, string stepText, Exception exception)
        {
            FeatureName = featureName;
            ScenarioName = scenarioName;
            StepText = stepText;
            Exception = exception;
        }

        public string FeatureName { get; }

        /// <summary>Null for a feature-level (parse) failure.</summary>
        public string ScenarioName { get; }

        /// <summary>Null for a feature-level (parse) failure.</summary>
        public string StepText { get; }

        public Exception Exception { get; }
    }
}
