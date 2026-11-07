using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>Marks a method to run before each scenario. May return <c>void</c> or <see cref="IEnumerator"/>.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class BeforeScenarioAttribute : Attribute { }

    /// <summary>Marks a method to run after each scenario. May return <c>void</c> or <see cref="IEnumerator"/>.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class AfterScenarioAttribute : Attribute { }

    /// <summary>A hook method that threw, together with the (unwrapped) exception it threw.</summary>
    public readonly struct HookFailure
    {
        public HookFailure(MethodInfo hook, Exception exception)
        {
            Hook = hook;
            Exception = exception;
        }

        public MethodInfo Hook { get; }
        public Exception Exception { get; }

        /// <summary>"DeclaringType.Method", for reports.</summary>
        public string HookName => Hook.DeclaringType?.Name + "." + Hook.Name;
    }

    /// <summary>
    /// Holds the <see cref="BeforeScenarioAttribute"/> and <see cref="AfterScenarioAttribute"/>
    /// methods found by scanning assemblies, and runs them against a scenario's container.
    /// </summary>
    public class HookRegistry
    {
        private const BindingFlags MethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private readonly List<MethodInfo> _beforeHooks = new List<MethodInfo>();
        private readonly List<MethodInfo> _afterHooks = new List<MethodInfo>();
        private readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();

        /// <summary>
        /// Collects every <see cref="BeforeScenarioAttribute"/> and <see cref="AfterScenarioAttribute"/>
        /// method in the assembly. Scanning the same assembly twice has no additional effect.
        /// </summary>
        public void ScanAssembly(Assembly asm)
        {
            if (!_scannedAssemblies.Add(asm))
            {
                return;
            }

            foreach (var type in StepRegistry.LoadableTypes(asm))
            {
                foreach (var method in type.GetMethods(MethodFlags))
                {
                    if (method.IsDefined(typeof(BeforeScenarioAttribute), inherit: false))
                    {
                        _beforeHooks.Add(method);
                    }

                    if (method.IsDefined(typeof(AfterScenarioAttribute), inherit: false))
                    {
                        _afterHooks.Add(method);
                    }
                }
            }
        }

        /// <summary>Registers <paramref name="method"/> as a before-scenario hook, without needing the attribute.</summary>
        public void AddBeforeScenario(MethodInfo method) => _beforeHooks.Add(method);

        /// <summary>Registers <paramref name="method"/> as an after-scenario hook, without needing the attribute.</summary>
        public void AddAfterScenario(MethodInfo method) => _afterHooks.Add(method);

        /// <summary>
        /// Runs every before-scenario hook, in discovery order, pumping any coroutine hooks to completion. Stops at
        /// the first hook that throws and rethrows that hook's own exception (not a reflection wrapper).
        /// </summary>
        public IEnumerator RunBeforeScenario(ScenarioContainer container)
        {
            return RunAndRethrow(_beforeHooks, container, stopAtFirstFailure: true);
        }

        /// <summary>
        /// Runs every after-scenario hook, in discovery order, pumping any coroutine hooks to completion. A failing
        /// hook does not stop the remaining after-hooks; the first failure is rethrown once they have all run.
        /// </summary>
        public IEnumerator RunAfterScenario(ScenarioContainer container)
        {
            return RunAndRethrow(_afterHooks, container, stopAtFirstFailure: false);
        }

        /// <summary>Like <see cref="RunBeforeScenario(ScenarioContainer)"/>, but reports a failure into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunBeforeScenario(ScenarioContainer container, List<HookFailure> failures)
        {
            return RunHooks(_beforeHooks, container, stopAtFirstFailure: true, failures);
        }

        /// <summary>Like <see cref="RunAfterScenario(ScenarioContainer)"/>, but reports failures into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunAfterScenario(ScenarioContainer container, List<HookFailure> failures)
        {
            return RunHooks(_afterHooks, container, stopAtFirstFailure: false, failures);
        }

        private static IEnumerator RunAndRethrow(List<MethodInfo> hooks, ScenarioContainer container, bool stopAtFirstFailure)
        {
            var failures = new List<HookFailure>();
            var run = RunHooks(hooks, container, stopAtFirstFailure, failures);
            try
            {
                while (run.MoveNext())
                {
                    yield return run.Current;
                }
            }
            finally
            {
                (run as IDisposable)?.Dispose();
            }

            if (failures.Count > 0)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0].Exception).Throw();
            }
        }

        private static IEnumerator RunHooks(List<MethodInfo> hooks, ScenarioContainer container, bool stopAtFirstFailure,
            List<HookFailure> failures)
        {
            // Snapshot so a hook registering another hook can't invalidate the iteration.
            foreach (var method in hooks.ToArray())
            {
                Exception failure = null;
                IEnumerator routine = null;
                try
                {
                    var instance = method.IsStatic ? null : container.Resolve(method.DeclaringType);
                    routine = CoroutinePump.Invoke(method, instance, null) as IEnumerator;
                }
                catch (Exception e)
                {
                    failure = CoroutinePump.Unwrap(e);
                }

                if (routine != null)
                {
                    var pump = CoroutinePump.Pump(routine, e => failure = e);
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

                if (failure != null)
                {
                    failures.Add(new HookFailure(method, failure));
                    if (stopAtFirstFailure)
                    {
                        yield break;
                    }
                }
            }
        }
    }
}
