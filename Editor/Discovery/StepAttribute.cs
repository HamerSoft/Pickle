using System;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// Base attribute for step-definition methods. The pattern is compiled once, when the
    /// attribute instance is created, via <see cref="StepPatternCompiler.Compile"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public abstract class StepAttribute : Attribute
    {
        protected StepAttribute(string pattern)
        {
            CompiledPattern = StepPatternCompiler.Compile(pattern);
        }

        public Regex CompiledPattern { get; }
    }

    /// <summary>Marks a method as a "Given" step definition.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class GivenAttribute : StepAttribute
    {
        public GivenAttribute(string pattern) : base(pattern) { }
    }

    /// <summary>Marks a method as a "When" step definition.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class WhenAttribute : StepAttribute
    {
        public WhenAttribute(string pattern) : base(pattern) { }
    }

    /// <summary>Marks a method as a "Then" step definition.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class ThenAttribute : StepAttribute
    {
        public ThenAttribute(string pattern) : base(pattern) { }
    }
}
