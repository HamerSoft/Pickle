using System;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// Base attribute for step-definition methods. The pattern is compiled lazily, on first use, via
    /// <see cref="StepPatternCompiler.CompileStep"/>, so a malformed pattern never throws out of the attribute's
    /// constructor (that would surface from reflection's <c>GetCustomAttributes</c> with no hint of which method
    /// is broken); <see cref="StepRegistry"/> catches it and reports it against the declaring method instead.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public abstract class StepAttribute : Attribute
    {
        CompiledStepPattern? _compiled;

        protected StepAttribute(string pattern)
        {
            Pattern = pattern;
        }

        /// <summary>The pattern exactly as written in the attribute.</summary>
        public string Pattern { get; }

        /// <summary>The compiled pattern. Throws if <see cref="Pattern"/> is not a valid Cucumber Expression or regex.</summary>
        public Regex CompiledPattern => Compiled.Regex;

        /// <summary>The compiled pattern together with each capture group's parameter type. Throws like <see cref="CompiledPattern"/>.</summary>
        public CompiledStepPattern Compiled
        {
            get
            {
                if (_compiled == null)
                    _compiled = StepPatternCompiler.CompileStep(Pattern);
                return _compiled.Value;
            }
        }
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
