using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Reporting;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Runs one <see cref="PickleScenarioCase"/>'s steps in order: a before-scenario hook pass, then each
    /// step (matched, argument-bound, invoked, and pumped if it returns a coroutine), then an after-scenario
    /// hook pass, recording the outcome to <see cref="ReportAccumulator"/> and rethrowing the first failure so
    /// the generated NUnit test fails normally.
    /// </summary>
    /// <remarks>
    /// <para>The after-scenario hooks always run and the result is always recorded: on success, on a step
    /// failure, and on a before-scenario hook failure. If the scenario's enumerator is abandoned part-way it is
    /// cleaned up either when the enumerator is disposed or, if nobody disposes it (Unity's test runner does not
    /// dispose a timed-out test's enumerator), at the start of the next scenario, so its state cannot leak into
    /// that next scenario.</para>
    /// <para>Failure precedence: the first failure wins and is the one rethrown - a before-hook failure (no steps
    /// run), otherwise the first failing step. An after-hook failure is rethrown only when nothing failed before
    /// it; otherwise it is recorded in the report alongside the original failure, which is left untouched.</para>
    /// </remarks>
    public static class ScenarioRunner
    {
        /// <summary>Prefix of the report entry for a failed before-scenario hook ("[BeforeScenario] Type.Method").</summary>
        public const string BeforeHookPrefix = "[BeforeScenario] ";

        /// <summary>Prefix of the report entry for a failed after-scenario hook ("[AfterScenario] Type.Method").</summary>
        public const string AfterHookPrefix = "[AfterScenario] ";

        /// <summary>Report entry text marking a scenario that was stopped before it finished.</summary>
        public const string AbandonedStepText = "[Scenario abandoned before it finished]";

        // Cleanup for a scenario that was started but never ran its after-hooks (abandoned and never disposed).
        static Action s_PendingCleanup;

        public static IEnumerator Run(PickleScenarioCase scenarioCase, string featureName, StepRegistry registry,
            ScenarioContainer container, HookRegistry hooks)
        {
            RunPendingCleanup();

            var stepResults = new List<PickleStepResult>();
            Exception failure = null;
            var afterHooksStarted = false;
            var recorded = false;

            void Record()
            {
                if (recorded)
                    return;
                recorded = true;
                ReportAccumulator.Record(new PickleScenarioResult
                {
                    FeatureName = featureName,
                    ScenarioTestName = scenarioCase.TestName,
                    Steps = stepResults
                });
            }

            Action cleanup = null;
            cleanup = () =>
            {
                if (ReferenceEquals(s_PendingCleanup, cleanup))
                    s_PendingCleanup = null;
                if (afterHooksStarted)
                    return;
                afterHooksStarted = true;

                stepResults.Add(new PickleStepResult(AbandonedStepText, false,
                    "The scenario was stopped before it finished; after-scenario hooks were run without waiting for frames."));
                var afterFailures = new List<HookFailure>();
                try
                {
                    CoroutinePump.RunSynchronously(hooks.RunAfterScenario(container, afterFailures));
                }
                catch (Exception e)
                {
                    stepResults.Add(new PickleStepResult(AfterHookPrefix, false, CoroutinePump.Unwrap(e).Message));
                }

                foreach (var f in afterFailures)
                    stepResults.Add(new PickleStepResult(AfterHookPrefix + f.HookName, false, f.Exception.Message));
                Record();
            };
            s_PendingCleanup = cleanup;

            try
            {
                var beforeFailures = new List<HookFailure>();
                var before = hooks.RunBeforeScenario(container, beforeFailures);
                try
                {
                    while (before.MoveNext())
                        yield return before.Current;
                }
                finally
                {
                    (before as IDisposable)?.Dispose();
                }

                if (beforeFailures.Count > 0)
                {
                    var f = beforeFailures[0];
                    stepResults.Add(new PickleStepResult(BeforeHookPrefix + f.HookName, false, f.Exception.Message));
                    failure = f.Exception;
                }
                else
                {
                    foreach (var step in scenarioCase.Steps)
                    {
                        IEnumerator routine;
                        try
                        {
                            var binding = registry.Match(step.Text);
                            var args = ArgumentExtractor.Extract(binding, step);
                            var instance = binding.Method.IsStatic ? null : container.Resolve(binding.DeclaringType);
                            routine = CoroutinePump.Invoke(binding.Method, instance, args) as IEnumerator;
                        }
                        catch (Exception e)
                        {
                            failure = CoroutinePump.Unwrap(e);
                            stepResults.Add(new PickleStepResult(step.Text, false, failure.Message));
                            break;
                        }

                        if (routine != null)
                        {
                            Exception stepFailure = null;
                            var pump = CoroutinePump.Pump(routine, e => stepFailure = e);
                            try
                            {
                                while (pump.MoveNext())
                                    yield return pump.Current;
                            }
                            finally
                            {
                                (pump as IDisposable)?.Dispose();
                            }

                            if (stepFailure != null)
                            {
                                failure = stepFailure;
                                stepResults.Add(new PickleStepResult(step.Text, false, failure.Message));
                                break;
                            }
                        }

                        stepResults.Add(new PickleStepResult(step.Text, true, null));
                    }
                }

                // Past this point the abandoned-scenario cleanup must not run the after-hooks a second time.
                afterHooksStarted = true;
                if (ReferenceEquals(s_PendingCleanup, cleanup))
                    s_PendingCleanup = null;

                var afterFailures = new List<HookFailure>();
                var after = hooks.RunAfterScenario(container, afterFailures);
                try
                {
                    while (after.MoveNext())
                        yield return after.Current;
                }
                finally
                {
                    (after as IDisposable)?.Dispose();
                }

                foreach (var f in afterFailures)
                {
                    stepResults.Add(new PickleStepResult(AfterHookPrefix + f.HookName, false, f.Exception.Message));
                    if (failure == null)
                        failure = f.Exception;
                }
            }
            finally
            {
                // Reached normally, or early when the enumerator is disposed mid-scenario: either way the
                // after-hooks have run (or run now) and the result is recorded exactly once.
                if (!afterHooksStarted)
                    cleanup();
                Record();
            }

            if (failure != null)
            {
                // Preserve the step's own stack trace - the user's primary debugging signal.
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        /// <summary>
        /// Finishes off a scenario that was started but abandoned without being disposed: runs its after-scenario
        /// hooks (synchronously) and records it as failed. Called automatically at the start of every scenario.
        /// </summary>
        public static void RunPendingCleanup()
        {
            var pending = s_PendingCleanup;
            s_PendingCleanup = null;
            pending?.Invoke();
        }
    }
}
