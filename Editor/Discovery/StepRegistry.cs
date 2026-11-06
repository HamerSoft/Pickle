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

    /// <summary>
    /// Holds the step-definition bindings found by scanning assemblies for
    /// <see cref="StepAttribute"/>-decorated methods, and matches step text against them.
    /// </summary>
    public class StepRegistry
    {
        private const BindingFlags MethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private readonly List<StepBinding> _bindings = new List<StepBinding>();
        private readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();

        /// <summary>
        /// Adds a binding for every <see cref="StepAttribute"/> method in the assembly.
        /// Scanning the same assembly twice has no additional effect.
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
                    var attributes = method.GetCustomAttributes(typeof(StepAttribute), inherit: false);
                    foreach (StepAttribute attribute in attributes)
                    {
                        _bindings.Add(new StepBinding(attribute.CompiledPattern, method));
                    }
                }
            }
        }

        /// <summary>
        /// Returns the single binding whose pattern matches <paramref name="stepText"/>.
        /// Throws <see cref="PickleMissingStepException"/> if none match, or
        /// <see cref="PickleAmbiguousStepException"/> if more than one match.
        /// </summary>
        public StepBinding Match(string stepText)
        {
            var matches = _bindings.Where(b => b.Pattern.IsMatch(stepText)).ToList();

            if (matches.Count == 0)
            {
                throw new PickleMissingStepException(stepText);
            }

            if (matches.Count > 1)
            {
                throw new PickleAmbiguousStepException(stepText, matches);
            }

            return matches[0];
        }
    }
}
