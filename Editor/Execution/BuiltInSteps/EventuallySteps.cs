using System;
using System.Collections;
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
        private readonly StepRegistry _registry;
        private readonly ScenarioContainer _container;
        private readonly IStepClock _clock;

        public EventuallySteps(StepRegistry registry, ScenarioContainer container, IStepClock clock)
        {
            _registry = registry;
            _container = container;
            _clock = clock;
        }

        /// <summary>
        /// Retries <paramref name="innerStepText"/> (matched and invoked exactly like a normal step) once per
        /// frame until it stops throwing, or throws <see cref="TimeoutException"/> once <paramref name="timeoutSeconds"/>
        /// have elapsed on the clock since this method started.
        /// </summary>
        [Then(@"^eventually (.*) within (\d+) seconds?$")]
        public IEnumerator Eventually(string innerStepText, int timeoutSeconds)
        {
            var deadline = _clock.Now + timeoutSeconds;

            // Let a missing/ambiguous step, or a DI-resolution failure (e.g. a circular dependency or a step class
            // with no public constructor), propagate immediately - these are all configuration/wiring errors that
            // retrying can never fix, since neither the registry nor the DI graph changes between frames. Matching,
            // argument extraction, and instance resolution all depend only on innerStepText, never on the attempt
            // number, so they happen once here rather than being repeated on every retry frame.
            StepBinding binding;
            try
            {
                binding = _registry.Match(innerStepText);
            }
            catch (PickleMissingStepException missing)
            {
                missing.Snippet = MissingStepSnippetGenerator.Generate("Then", innerStepText);
                throw;
            }
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Then", innerStepText, null, null));
            var instance = binding.Method.IsStatic ? null : _container.Resolve(binding.DeclaringType);

            while (true)
            {
                Exception failure = null;
                IEnumerator routine = null;
                try
                {
                    routine = CoroutineRunner.Invoke(binding.Method, instance, args) as IEnumerator;
                }
                catch (Exception e)
                {
                    failure = CoroutineRunner.Unwrap(e);
                }

                // An IEnumerator-returning inner step only runs its body when pumped (C# iterators are lazy). A
                // failure part-way through counts as a failed attempt and is retried exactly like a synchronous one.
                if (routine != null)
                {
                    var pump = CoroutineRunner.Run(routine, e => failure = e);
                    try
                    {
                        while (pump.MoveNext())
                        {
                            yield return pump.Current;
                        }
                    }
                    finally
                    {
                        (pump as IDisposable)?.Dispose();
                    }
                }

                if (failure == null)
                {
                    yield break;
                }

                if (_clock.Now >= deadline)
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
