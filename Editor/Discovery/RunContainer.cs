using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>A constructor-injection container scoped to one Test Runner invocation, living as long as
    /// ScenarioRunner.CurrentRunContainer does. Like FeatureContainer, it never auto-constructs a type just
    /// because something asked for it - only what a [BeforeTestRun] hook explicitly Register{T}s is run-scoped.</summary>
    public class RunContainer
    {
        private readonly Dictionary<Type, object> _instances = new();

        public void Register<T>(T instance) => _instances[typeof(T)] = instance;

        internal bool TryResolve(Type type, out object instance) => _instances.TryGetValue(type, out instance);
    }
}
