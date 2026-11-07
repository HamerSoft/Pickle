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
        private const BindingFlags MethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private readonly List<StepBinding> _bindings = new List<StepBinding>();
        private readonly List<InvalidStepDefinition> _invalid = new List<InvalidStepDefinition>();
        private readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();

        /// <summary>Every binding registered so far.</summary>
        public IReadOnlyList<StepBinding> Bindings => _bindings;

        /// <summary>Every step definition found so far whose pattern could not be compiled.</summary>
        public IReadOnlyList<InvalidStepDefinition> InvalidDefinitions => _invalid;

        /// <summary>
        /// Adds a binding for every <see cref="StepAttribute"/> method in the assembly.
        /// Scanning the same assembly twice has no additional effect. A method with a malformed pattern does not
        /// abort the scan: it is recorded in <see cref="InvalidDefinitions"/> and the scan carries on.
        /// </summary>
        public void ScanAssembly(Assembly asm)
        {
            if (!_scannedAssemblies.Add(asm))
            {
                return;
            }

            foreach (var type in LoadableTypes(asm))
            {
                ScanType(type);
            }
        }

        /// <summary>
        /// <see cref="Assembly.GetTypes"/> throws <see cref="ReflectionTypeLoadException"/> for the whole
        /// assembly the moment any single type in it fails to load (e.g. a platform-stripped dependency) - an
        /// assembly-wide failure would crash discovery for every feature file in it, contradicting the "one bad
        /// input fails one test" principle every other failure path in this class already follows. The types that
        /// did load successfully are still returned.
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

        /// <summary>Adds a binding for every <see cref="StepAttribute"/> method declared on <paramref name="type"/>.</summary>
        public void ScanType(Type type)
        {
            foreach (var method in type.GetMethods(MethodFlags))
            {
                object[] attributes;
                try
                {
                    attributes = method.GetCustomAttributes(typeof(StepAttribute), inherit: false);
                }
                catch (Exception e)
                {
                    _invalid.Add(new InvalidStepDefinition(method, null, Unwrap(e)));
                    continue;
                }

                foreach (StepAttribute attribute in attributes)
                {
                    try
                    {
                        var compiled = attribute.Compiled;
                        _bindings.Add(new StepBinding(compiled.Regex, method, compiled.ParameterTypeNames));
                    }
                    catch (Exception e)
                    {
                        _invalid.Add(new InvalidStepDefinition(method, attribute.Pattern, Unwrap(e)));
                    }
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
        public StepBinding Match(string stepText)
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
