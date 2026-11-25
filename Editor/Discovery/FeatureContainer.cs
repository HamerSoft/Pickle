using System;
using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// A constructor-injection container scoped to one feature file, living as long as
    /// <see cref="HamerSoft.Pickle.Editor.Execution.PickleFeatureRun"/> does. Unlike
    /// <see cref="ScenarioContainer"/>, it never auto-constructs a type just because something asked for it -
    /// only what a <c>[BeforeFeature]</c> hook explicitly <see cref="Register{T}"/>s is feature-scoped; every
    /// other type still gets a fresh, scenario-scoped instance from <see cref="ScenarioContainer"/>.
    /// </summary>
    public class FeatureContainer
    {
        private readonly Dictionary<Type, object> _instances = new();
        private readonly RunContainer _parent;

        public FeatureContainer(RunContainer parent = null) => _parent = parent;

        /// <summary>Seeds the container with an existing instance, returned for every scenario's request of type T.</summary>
        public void Register<T>(T instance) => _instances[typeof(T)] = instance;

        /// <summary>Returns whatever was registered for <paramref name="type"/>, falling back to the parent
        /// <see cref="RunContainer"/> (if any) - without ever constructing anything.</summary>
        internal bool TryResolve(Type type, out object instance) =>
            _instances.TryGetValue(type, out instance) || (_parent != null && _parent.TryResolve(type, out instance));
    }
}
