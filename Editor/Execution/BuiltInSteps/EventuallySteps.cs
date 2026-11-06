using System;
using System.Collections;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Execution.BuiltInSteps
{
    /// <summary>
    /// Built-in "Then" step that retries an inner step - looked up through the same <see cref="StepRegistry"/>
    /// user-written steps are matched against - until it stops throwing, or gives up with a
    /// <see cref="TimeoutException"/> once <c>timeoutSeconds</c> have elapsed according to the supplied
    /// <see cref="IStepClock"/>.
    /// </summary>
    public class EventuallySteps
    {
        readonly StepRegistry m_Registry;
        readonly ScenarioContainer m_Container;
        readonly IStepClock m_Clock;

        public EventuallySteps(StepRegistry registry, ScenarioContainer container, IStepClock clock)
        {
            m_Registry = registry;
            m_Container = container;
            m_Clock = clock;
        }

        /// <summary>
        /// Retries <paramref name="innerStepText"/> (matched and invoked exactly like a normal step) once per
        /// frame until it stops throwing, or throws <see cref="TimeoutException"/> once <paramref name="timeoutSeconds"/>
        /// have elapsed on the clock since this method started.
        /// </summary>
        [Then(@"^eventually (.*) within (\d+) seconds?$")]
        public IEnumerator Eventually(string innerStepText, int timeoutSeconds)
        {
            var deadline = m_Clock.Now + timeoutSeconds;

            while (true)
            {
                // Let a missing/ambiguous step, or a DI-resolution failure (e.g. a circular dependency
                // or a step class with no public constructor), propagate immediately - these are all
                // configuration/wiring errors that retrying can never fix, since neither the registry
                // nor the DI graph changes between frames.
                var binding = m_Registry.Match(innerStepText);
                var args = ArgumentExtractor.Extract(binding, new PickleStep("Then", innerStepText, null, null));
                var instance = binding.Method.IsStatic ? null : m_Container.Resolve(binding.DeclaringType);

                Exception failure = null;
                try
                {
                    binding.Method.Invoke(instance, args);
                }
                catch (TargetInvocationException e)
                {
                    failure = e.InnerException ?? e;
                }
                catch (Exception e)
                {
                    failure = e;
                }

                if (failure == null)
                {
                    yield break;
                }

                if (m_Clock.Now >= deadline)
                {
                    throw new TimeoutException(
                        $"Step \"{innerStepText}\" did not pass within {timeoutSeconds} second(s): {failure.Message}",
                        failure);
                }

                yield return null;
            }
        }
    }
}
