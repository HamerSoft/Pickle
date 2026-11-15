using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// The reflection-scanning skeleton shared by <see cref="StepRegistry"/> and
    /// <see cref="HamerSoft.Pickle.Editor.Execution.HookRegistry"/>: scan an assembly once,
    /// enumerate its loadable types, and visit every method matching <see cref="METHOD_FLAGS"/>.
    /// Stateless by design - the "already scanned" dedup set is owned by the caller and passed
    /// in, never cached here, so nothing here can hold a stale reference across a domain reload.
    /// </summary>
    internal static class AssemblyScanning
    {
        internal const BindingFlags METHOD_FLAGS =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        /// <summary>
        /// The reason a method (or its declaring type) is disabled via <see cref="PickleDisabledAttribute"/>, or
        /// <c>null</c> if neither carries one. A method's own attribute takes precedence over its class's. The
        /// attribute's mere presence always means disabled, even if its <c>reason</c> argument was itself null:
        /// that case reports an empty reason rather than reading as "not disabled".
        /// </summary>
        internal static string DisabledReason(MethodInfo method)
        {
            if (method.GetCustomAttribute<PickleDisabledAttribute>() is { } onMethod)
                return onMethod.Reason ?? string.Empty;

            var onType = method.DeclaringType?.GetCustomAttribute<PickleDisabledAttribute>();
            return onType != null ? onType.Reason ?? string.Empty : null;
        }

        /// <summary>
        /// <see cref="Assembly.GetTypes"/> throws <see cref="ReflectionTypeLoadException"/> for the whole
        /// assembly the moment any single type in it fails to load (e.g. a platform-stripped dependency) - an
        /// assembly-wide failure would crash discovery for every feature file in it, contradicting the "one bad
        /// input fails one test" principle every other failure path in this package already follows. The types
        /// that did load successfully are still returned.
        /// </summary>
        private static IEnumerable<Type> LoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null);
            }
        }

        /// <summary>
        /// Invokes <paramref name="onMethod"/> for every method matching <see cref="METHOD_FLAGS"/>, across every
        /// loadable type in <paramref name="assembly"/> that <paramref name="includeType"/> accepts (or every type,
        /// when <paramref name="includeType"/> is <c>null</c>). Scanning the same assembly twice against the same
        /// <paramref name="scanned"/> set has no additional effect - including with a different
        /// <paramref name="includeType"/>, since the dedup guard is keyed on the assembly alone, before any filter
        /// runs; <paramref name="scanned"/> is the caller's own field, so independent callers (e.g. separate
        /// registries) never share dedup state.
        /// </summary>
        internal static void ScanAssemblyMethods(Assembly assembly, HashSet<Assembly> scanned, Action<MethodInfo> onMethod,
            Func<Type, bool> includeType = null)
        {
            if (!scanned.Add(assembly))
            {
                return;
            }

            foreach (var type in LoadableTypes(assembly))
            {
                if (includeType != null && !includeType(type))
                {
                    continue;
                }

                foreach (var method in type.GetMethods(METHOD_FLAGS))
                {
                    onMethod(method);
                }
            }
        }
    }
}
