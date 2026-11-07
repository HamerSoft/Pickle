using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>A step-definition method together with the compiled pattern that matches its step text.</summary>
    public readonly struct StepBinding
    {
        public StepBinding(Regex pattern, MethodInfo method)
            : this(pattern, method, null)
        {
        }

        public StepBinding(Regex pattern, MethodInfo method, IReadOnlyList<string> parameterTypeNames)
        {
            Pattern = pattern;
            Method = method;
            DeclaringType = method.DeclaringType;
            ParameterTypeNames = parameterTypeNames;
        }

        public Regex Pattern { get; }
        public MethodInfo Method { get; }
        public Type DeclaringType { get; }

        /// <summary>
        /// The Cucumber Expression parameter type (<c>int</c>, <c>string</c>, ...) behind each capture group, or null
        /// when the pattern is a raw regex.
        /// </summary>
        public IReadOnlyList<string> ParameterTypeNames { get; }
    }
}
