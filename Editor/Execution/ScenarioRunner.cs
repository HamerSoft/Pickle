using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Reporting;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Runs one <see cref="PickleScenarioCase"/>'s steps in order: a before-scenario hook pass, then each
    /// step (matched, argument-bound, invoked, and pumped if it returns a coroutine), then an after-scenario
    /// hook pass, recording the outcome to <see cref="ReportAccumulator"/> and rethrowing any step failure so
    /// the generated NUnit test fails normally.
    /// </summary>
    public static class ScenarioRunner
    {
        public static IEnumerator Run(PickleScenarioCase scenarioCase, string featureName, StepRegistry registry,
            ScenarioContainer container, HookRegistry hooks)
        {
            var before = hooks.RunBeforeScenario(container);
            while (before.MoveNext())
            {
                yield return before.Current;
            }

            var stepResults = new List<PickleStepResult>();
            Exception failure = null;

            foreach (var step in scenarioCase.Steps)
            {
                object[] args = null;
                StepBinding binding = default;

                try
                {
                    binding = registry.Match(step.Text);
                    args = ArgumentExtractor.Extract(binding, step);
                }
                catch (Exception e)
                {
                    stepResults.Add(new PickleStepResult(step.Text, false, e.Message));
                    failure = e;
                    break;
                }

                IEnumerator pumping = null;
                try
                {
                    var instance = binding.Method.IsStatic ? null : container.Resolve(binding.DeclaringType);
                    var result = binding.Method.Invoke(instance, args);
                    if (result is IEnumerator it)
                    {
                        pumping = it;
                    }
                }
                catch (TargetInvocationException e)
                {
                    var inner = e.InnerException ?? e;
                    stepResults.Add(new PickleStepResult(step.Text, false, inner.Message));
                    failure = inner;
                    break;
                }
                catch (Exception e)
                {
                    stepResults.Add(new PickleStepResult(step.Text, false, e.Message));
                    failure = e;
                    break;
                }

                if (pumping != null)
                {
                    var pumpFailed = false;
                    while (true)
                    {
                        bool moved;
                        try
                        {
                            moved = pumping.MoveNext();
                        }
                        catch (Exception e)
                        {
                            stepResults.Add(new PickleStepResult(step.Text, false, e.Message));
                            failure = e;
                            pumpFailed = true;
                            break;
                        }

                        if (!moved)
                        {
                            break;
                        }

                        yield return pumping.Current;
                    }

                    if (pumpFailed)
                    {
                        break;
                    }
                }

                stepResults.Add(new PickleStepResult(step.Text, true, null));
            }

            var after = hooks.RunAfterScenario(container);
            while (after.MoveNext())
            {
                yield return after.Current;
            }

            var scenarioResult = new PickleScenarioResult
            {
                FeatureName = featureName,
                ScenarioTestName = scenarioCase.TestName,
                Steps = stepResults
            };
            ReportAccumulator.Record(scenarioResult);

            if (failure != null)
            {
                throw failure;
            }
        }
    }
}
