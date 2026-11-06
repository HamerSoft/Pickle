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

            foreach (var type in asm.GetTypes())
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

        /// <summary>Runs every before-scenario hook, in discovery order, pumping any coroutine hooks to completion.</summary>
        public IEnumerator RunBeforeScenario(ScenarioContainer container)
        {
            return RunHooks(_beforeHooks, container);
        }

        /// <summary>Runs every after-scenario hook, in discovery order, pumping any coroutine hooks to completion.</summary>
        public IEnumerator RunAfterScenario(ScenarioContainer container)
        {
            return RunHooks(_afterHooks, container);
        }

        private static IEnumerator RunHooks(List<MethodInfo> hooks, ScenarioContainer container)
        {
            foreach (var method in hooks)
            {
                var instance = method.IsStatic ? null : container.Resolve(method.DeclaringType);
                var result = method.Invoke(instance, null);

                if (result is IEnumerator it)
                {
                    while (it.MoveNext())
                    {
                        yield return it.Current;
                    }
                }
            }
        }
    }
}
