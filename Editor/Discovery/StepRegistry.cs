using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>Thrown when no registered step definition matches a step's text.</summary>
    public class PickleMissingStepException : Exception
    {
        public PickleMissingStepException(string stepText)
            : base($"No step definition matches step text: \"{stepText}\"") { }

        /// <summary>Set by whichever caller decorates this exception with a generated step-definition stub.</summary>
        public string Snippet { get; set; }

        public override string Message => Snippet == null ? base.Message : base.Message + "\n\n" + Snippet;
    }

    /// <summary>Thrown when more than one registered step definition matches a step's text.</summary>
    public class PickleAmbiguousStepException : Exception
    {
        public PickleAmbiguousStepException(string stepText, IEnumerable<StepBinding> bindings)
            : base(BuildMessage(stepText, bindings)) { }

        private static string BuildMessage(string stepText, IEnumerable<StepBinding> bindings)
        {
            var sb = new StringBuilder();
            sb.Append($"Ambiguous step text: \"{stepText}\" matches multiple step definitions:");
            foreach (var binding in bindings)
            {
                sb.Append($"\n  - {binding.DeclaringType?.FullName}.{binding.Method.Name}");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Thrown when a step's text matches no live binding, but does match one or more
    /// <see cref="PickleDisabledAttribute"/>-disabled step definitions. Names each disabled definition and its reason,
    /// instead of the generic <see cref="PickleMissingStepException"/>.
    /// </summary>
    public class PickleDisabledStepException : Exception
    {
        public PickleDisabledStepException(string stepText, IReadOnlyList<StepBinding> disabledBindings)
            : base(BuildMessage(stepText, disabledBindings))
        {
            DisabledBindings = disabledBindings;
        }

        public IReadOnlyList<StepBinding> DisabledBindings { get; }

        private static string BuildMessage(string stepText, IEnumerable<StepBinding> disabledBindings)
        {
            var sb = new StringBuilder();
            sb.Append($"Step text \"{stepText}\" matches only disabled step definitions:");
            foreach (var binding in disabledBindings)
            {
                sb.Append($"\n  - {binding.DeclaringType?.FullName}.{binding.Method.Name} (disabled: \"{AssemblyScanning.DisabledReason(binding.Method)}\")");
            }
            return sb.ToString();
        }
    }

    /// <summary>A step-definition method whose step attribute could not be read or whose pattern could not be compiled.</summary>
    public readonly struct InvalidStepDefinition
    {
        public InvalidStepDefinition(MethodInfo method, string pattern, Exception error)
        {
            Method = method;
            Pattern = pattern;
            Error = error;
        }

        public MethodInfo Method { get; }

        /// <summary>The offending pattern, or null if the attribute itself could not be read.</summary>
        public string Pattern { get; }

        public Exception Error { get; }

        public override string ToString()
        {
            var pattern = Pattern != null ? $" [pattern \"{Pattern}\"]" : string.Empty;
            return $"{Method.DeclaringType?.FullName}.{Method.Name}{pattern}: {Error.Message}";
        }
    }

    /// <summary>
    /// Thrown when matching against a registry that contains step definitions whose patterns are invalid. Names
    /// every broken definition (declaring type, method, pattern and the compiler's message).
    /// </summary>
    public class PickleInvalidStepDefinitionException : Exception
    {
        public IReadOnlyList<InvalidStepDefinition> InvalidDefinitions { get; }

        public PickleInvalidStepDefinitionException(IReadOnlyList<InvalidStepDefinition> invalidDefinitions)
            : base(BuildMessage(invalidDefinitions), invalidDefinitions.Count > 0 ? invalidDefinitions[0].Error : null)
        {
            InvalidDefinitions = invalidDefinitions;
        }

        private static string BuildMessage(IEnumerable<InvalidStepDefinition> invalidDefinitions)
        {
            var sb = new StringBuilder("One or more step definitions have an invalid pattern; fix them before any scenario can run:");
            foreach (var definition in invalidDefinitions)
            {
                sb.Append("\n  - ").Append(definition);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Holds the step-definition bindings found by scanning assemblies for
    /// <see cref="StepAttribute"/>-decorated methods, and matches step text against them.
    /// </summary>
    public class StepRegistry
    {
        private readonly List<StepBinding> _bindings = new List<StepBinding>();
        private readonly List<StepBinding> _disabled = new List<StepBinding>();
        private readonly List<InvalidStepDefinition> _invalid = new List<InvalidStepDefinition>();
        private readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();

        /// <summary>Every binding registered so far.</summary>
        public IReadOnlyList<StepBinding> Bindings => _bindings;

        /// <summary>Every step definition found so far whose pattern could not be compiled.</summary>
        public IReadOnlyList<InvalidStepDefinition> InvalidDefinitions => _invalid;

        /// <summary>
        /// Adds a binding for every <see cref="StepAttribute"/> method in the assembly, on a type <paramref name="includeType"/>
        /// accepts (or every type, when <paramref name="includeType"/> is <c>null</c>).
        /// Scanning the same assembly twice has no additional effect - including with a different
        /// <paramref name="includeType"/>: the dedup guard is keyed on the assembly alone, before any filter runs,
        /// so a second call's filter is never consulted once the first has scanned it. A method with a malformed
        /// pattern does not abort the scan: it is recorded in <see cref="InvalidDefinitions"/> and the scan carries on.
        /// </summary>
        public void ScanAssembly(Assembly asm, Func<Type, bool> includeType = null)
        {
            AssemblyScanning.ScanAssemblyMethods(asm, _scannedAssemblies, ScanMethod, includeType);
        }

        /// <summary>Adds a binding for every <see cref="StepAttribute"/> method declared on <paramref name="type"/>.</summary>
        public void ScanType(Type type)
        {
            foreach (var method in type.GetMethods(AssemblyScanning.METHOD_FLAGS))
            {
                ScanMethod(method);
            }
        }

        private void ScanMethod(MethodInfo method)
        {
            object[] attributes;
            try
            {
                attributes = method.GetCustomAttributes(typeof(StepAttribute), inherit: false);
            }
            catch (Exception e)
            {
                _invalid.Add(new InvalidStepDefinition(method, null, Unwrap(e)));
                return;
            }

            foreach (StepAttribute attribute in attributes)
            {
                try
                {
                    var compiled = attribute.Compiled;
                    var binding = new StepBinding(compiled.Regex, method, compiled.ParameterTypeNames);
                    if (AssemblyScanning.DisabledReason(method) != null)
                        _disabled.Add(binding);
                    else
                        _bindings.Add(binding);
                }
                catch (Exception e)
                {
                    _invalid.Add(new InvalidStepDefinition(method, attribute.Pattern, Unwrap(e)));
                }
            }
        }

        /// <summary>
        /// Returns the single binding whose pattern matches <paramref name="stepText"/>.
        /// Throws <see cref="PickleAmbiguousStepException"/> if more than one valid binding matches. If none do,
        /// throws <see cref="PickleInvalidStepDefinitionException"/> when any scanned step definition has a
        /// malformed pattern (a broken pattern might have been the one this step was meant to match, so a plain
        /// "missing step" would be misleading), otherwise <see cref="PickleMissingStepException"/>. A step that
        /// already matches a valid binding unambiguously succeeds regardless of unrelated invalid definitions
        /// elsewhere in the assembly - one broken pattern must not fail every other scenario's steps too.
        /// </summary>
        public virtual StepBinding Match(string stepText)
        {
            var matches = _bindings.Where(b => b.Pattern.IsMatch(stepText)).ToList();

            if (matches.Count > 1)
            {
                throw new PickleAmbiguousStepException(stepText, matches);
            }

            if (matches.Count == 1)
            {
                return matches[0];
            }

            var disabledMatches = _disabled.Where(b => b.Pattern.IsMatch(stepText)).ToList();
            if (disabledMatches.Count > 0)
            {
                throw new PickleDisabledStepException(stepText, disabledMatches);
            }

            if (_invalid.Count > 0)
            {
                throw new PickleInvalidStepDefinitionException(_invalid.ToList());
            }

            throw new PickleMissingStepException(stepText);
        }

        private static Exception Unwrap(Exception e)
        {
            while ((e is TargetInvocationException || e is CustomAttributeFormatException) && e.InnerException != null)
                e = e.InnerException;
            return e;
        }
    }
}
