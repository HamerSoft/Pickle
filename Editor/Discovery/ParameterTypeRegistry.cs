using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// Marks a static method as a custom Cucumber Expression parameter type: <paramref name="name"/> is the
    /// name used as <c>{name}</c> in a step pattern, <paramref name="pattern"/> is the regex matching its raw
    /// text. The method itself must be <c>static</c>, take exactly one <see cref="string"/> parameter, and
    /// return a non-<c>void</c> type - it converts the matched raw text into the parameter's value.
    /// </summary>
    /// <remarks>
    /// Registration must complete before the first scenario in the process runs: step patterns are compiled
    /// lazily, the first time they're read, so a <c>{name}</c> placeholder resolves against whatever is
    /// registered at that moment. <see cref="HamerSoft.Pickle.Editor.Execution.PickleFeatureRun.For"/> scans for
    /// this attribute before any step/hook scanning, which covers every normal test-assembly setup; a
    /// registration added after test discovery/execution has already begun may be too late for a pattern
    /// that was compiled against the registry without it.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ParameterTypeAttribute : Attribute
    {
        public string Name { get; }
        public string Pattern { get; }

        public ParameterTypeAttribute(string name, string pattern)
        {
            Name = name;
            Pattern = pattern;
        }
    }

    /// <summary>A <see cref="ParameterTypeAttribute"/> method whose shape is invalid, or whose registration conflicted.</summary>
    public readonly struct InvalidParameterTypeDefinition
    {
        public InvalidParameterTypeDefinition(MethodInfo method, string name, Exception error)
        {
            Method = method;
            Name = name;
            Error = error;
        }

        public MethodInfo Method { get; }

        public string Name { get; }

        public Exception Error { get; }

        public override string ToString() =>
            $"{Method.DeclaringType?.FullName}.{Method.Name} [{Name}]: {Error.Message}";
    }

    /// <summary>Thrown when a <see cref="ParameterTypeAttribute"/> method's shape is invalid: not static, not
    /// exactly one <see cref="string"/> parameter, or a <c>void</c> return type.</summary>
    public class PickleParameterTypeShapeException : Exception
    {
        public PickleParameterTypeShapeException(string reason) : base(reason) { }
    }

    /// <summary>
    /// Holds the custom parameter types found by scanning assemblies for <see cref="ParameterTypeAttribute"/>-decorated
    /// methods, registering each with <see cref="StepPatternCompiler"/>.
    /// </summary>
    public class ParameterTypeRegistry
    {
        private readonly List<InvalidParameterTypeDefinition> _invalid = new List<InvalidParameterTypeDefinition>();
        private readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();

        /// <summary>Every <see cref="ParameterTypeAttribute"/> method found so far whose shape was invalid or whose registration conflicted.</summary>
        public IReadOnlyList<InvalidParameterTypeDefinition> InvalidDefinitions => _invalid;

        /// <summary>
        /// Registers every <see cref="ParameterTypeAttribute"/> method in the assembly, on a type
        /// <paramref name="includeType"/> accepts (or every type, when <paramref name="includeType"/> is
        /// <c>null</c>). Scanning the same assembly twice has no additional effect - including with a different
        /// <paramref name="includeType"/>: the dedup guard is keyed on the assembly alone, before any filter
        /// runs, so a second call's filter is never consulted once the first has scanned it. A malformed
        /// definition does not abort the scan: it is recorded in <see cref="InvalidDefinitions"/> and the scan
        /// carries on.
        /// </summary>
        public void ScanAssembly(Assembly asm, Func<Type, bool> includeType = null)
        {
            AssemblyScanning.ScanAssemblyMethods(asm, _scannedAssemblies, ScanMethod, includeType);
        }

        /// <summary>Registers every <see cref="ParameterTypeAttribute"/> method declared on <paramref name="type"/>.</summary>
        public void ScanType(Type type)
        {
            foreach (var method in type.GetMethods(AssemblyScanning.METHOD_FLAGS))
            {
                ScanMethod(method);
            }
        }

        private void ScanMethod(MethodInfo method)
        {
            ParameterTypeAttribute attribute;
            try
            {
                // Matches StepRegistry.ScanMethod's defensive pattern: a malformed attribute blob reading
                // through reflection must not escape and abort the whole assembly's scan either.
                if (AssemblyScanning.DisabledReason(method) != null)
                {
                    return;
                }

                attribute = method.GetCustomAttribute<ParameterTypeAttribute>(inherit: false);
                if (attribute == null)
                {
                    return;
                }
            }
            catch (Exception e)
            {
                _invalid.Add(new InvalidParameterTypeDefinition(method, null, Unwrap(e)));
                return;
            }

            try
            {
                if (!method.IsStatic)
                    throw new PickleParameterTypeShapeException(
                        $"[ParameterType(\"{attribute.Name}\")] method '{method.Name}' must be static.");

                var parameters = method.GetParameters();
                if (parameters.Length != 1 || parameters[0].ParameterType != typeof(string))
                    throw new PickleParameterTypeShapeException(
                        $"[ParameterType(\"{attribute.Name}\")] method '{method.Name}' must take exactly one string parameter.");

                if (method.ReturnType == typeof(void))
                    throw new PickleParameterTypeShapeException(
                        $"[ParameterType(\"{attribute.Name}\")] method '{method.Name}' must not return void.");

                StepPatternCompiler.Register(attribute.Name, attribute.Pattern, raw => InvokeConverter(method, raw), method, method.ReturnType);
            }
            catch (Exception e)
            {
                _invalid.Add(new InvalidParameterTypeDefinition(method, attribute.Name, Unwrap(e)));
            }
        }

        /// <summary>
        /// Invokes the converter method, unwrapping <see cref="TargetInvocationException"/> so the real
        /// exception a converter throws (its type and <see cref="Exception.Message"/>) reaches
        /// <see cref="HamerSoft.Pickle.Editor.Discovery.ArgumentExtractor.Convert"/> directly, instead of
        /// the generic "Exception has been thrown by the target of an invocation" wrapper message
        /// <see cref="MethodInfo.Invoke"/> would otherwise produce (ADR 0012).
        /// </summary>
        private static object InvokeConverter(MethodInfo method, string raw)
        {
            try
            {
                return method.Invoke(null, new object[] { raw });
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                // Preserve the inner exception's own stack trace rather than losing it to a plain `throw`.
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw; // unreachable - ExceptionDispatchInfo.Throw() never returns
            }
        }

        private static Exception Unwrap(Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null)
                e = e.InnerException;
            return e;
        }
    }

    /// <summary>Direct-call API for registering a custom Cucumber Expression parameter type, without needing <see cref="ParameterTypeAttribute"/>.</summary>
    public static class ParameterTypes
    {
        /// <summary>Registers <paramref name="name"/> as a Cucumber Expression parameter type matched by <paramref name="pattern"/>,
        /// converting its matched raw text via <paramref name="converter"/>. Re-registering the exact same
        /// <c>(name, pattern, converter)</c> is a silent no-op; registering a built-in name, or a different
        /// pattern or converter under an already-taken name, throws <see cref="PickleParameterTypeConflictException"/>.</summary>
        /// <remarks>
        /// Must be called before the first scenario in the process runs - e.g. from an
        /// <c>[InitializeOnLoadMethod]</c> - since step patterns compile lazily on first read. A call made after
        /// test discovery/execution has begun may be too late for a pattern that was already compiled against
        /// the registry without it.
        /// </remarks>
        public static void Register<T>(string name, string pattern, Func<string, T> converter) =>
            // The registering assembly - not necessarily where converter's own target method is declared (e.g. a
            // method-group reference to a framework method, such as Guid.Parse) - is what DataTableConverter's
            // per-T-assembly reuse scoping needs; GetCallingAssembly() is this method's caller, reliably.
            StepPatternCompiler.Register(name, pattern, raw => (object)converter(raw), converter, typeof(T), Assembly.GetCallingAssembly());
    }
}
