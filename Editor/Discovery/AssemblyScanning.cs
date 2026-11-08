using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// The reflection-scanning skeleton shared by <see cref="StepRegistry"/> and
    /// <see cref="HamerSoft.Pickle.Editor.Execution.HookRegistry"/>: scan an assembly once,
    /// enumerate its loadable types, and visit every method matching <see cref="MethodFlags"/>.
    /// Stateless by design - the "already scanned" dedup set is owned by the caller and passed
    /// in, never cached here, so nothing here can hold a stale reference across a domain reload.
    /// </summary>
    internal static class AssemblyScanning
    {
        internal const BindingFlags MethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        /// <summary>
        /// <see cref="Assembly.GetTypes"/> throws <see cref="ReflectionTypeLoadException"/> for the whole
        /// assembly the moment any single type in it fails to load (e.g. a platform-stripped dependency) - an
        /// assembly-wide failure would crash discovery for every feature file in it, contradicting the "one bad
        /// input fails one test" principle every other failure path in this package already follows. The types
        /// that did load successfully are still returned.
        /// </summary>
        internal static IEnumerable<Type> LoadableTypes(Assembly asm)
        {
            try
            {
                return asm.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null);
            }
        }

        /// <summary>
        /// Invokes <paramref name="onMethod"/> for every method matching <see cref="MethodFlags"/>, across every
        /// loadable type in <paramref name="asm"/>. Scanning the same assembly twice against the same
        /// <paramref name="scanned"/> set has no additional effect; <paramref name="scanned"/> is the caller's
        /// own field, so independent callers (e.g. separate registries) never share dedup state.
        /// </summary>
        internal static void ScanAssemblyMethods(Assembly asm, HashSet<Assembly> scanned, Action<MethodInfo> onMethod)
        {
            if (!scanned.Add(asm))
            {
                return;
            }

            foreach (var type in LoadableTypes(asm))
            {
                foreach (var method in type.GetMethods(MethodFlags))
                {
                    onMethod(method);
                }
            }
        }
    }
}
