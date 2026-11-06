using System;
using System.Reflection;
using System.Text.RegularExpressions;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>A step-definition method together with the compiled pattern that matches its step text.</summary>
    public readonly struct StepBinding
    {
        public StepBinding(Regex pattern, MethodInfo method)
        {
            Pattern = pattern;
            Method = method;
            DeclaringType = method.DeclaringType;
        }

        public Regex Pattern { get; }
        public MethodInfo Method { get; }
        public Type DeclaringType { get; }
    }
}
