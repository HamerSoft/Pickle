using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>Thrown when resolving a type requires that same type again while it is still being constructed.</summary>
    public class PickleCircularDependencyException : Exception
    {
        public PickleCircularDependencyException(IEnumerable<Type> cycle)
            : base(BuildMessage(cycle)) { }

        static string BuildMessage(IEnumerable<Type> cycle)
        {
            return "Circular dependency detected while resolving scenario dependencies: "
                   + string.Join(" -> ", cycle.Select(t => t.FullName));
        }
    }

    /// <summary>
    /// Constructor-injection container scoped to a single scenario. Each scenario gets a fresh
    /// instance, so state is shared between steps within the scenario but never across scenarios.
    /// </summary>
    public class ScenarioContainer
    {
        private readonly Dictionary<Type, object> _instances = new();
        private readonly FeatureContainer _parent;

        public ScenarioContainer(FeatureContainer parent = null)
        {
            // A step class asking for the ScenarioContainer (e.g. the built-in Eventually step, which resolves its
            // inner step through it) must get this scenario's container, not a fresh, empty one built by Resolve.
            _instances[typeof(ScenarioContainer)] = this;
            _parent = parent;
            if (parent != null)
                _instances[typeof(FeatureContainer)] = parent;
        }

        /// <summary>Seeds the container with an existing instance, returned for requests of type T.</summary>
        public void Register<T>(T instance)
        {
            _instances[typeof(T)] = instance;
        }

        /// <summary>Returns the cached instance for the type, constructing it (and its dependencies) on first request.</summary>
        public object Resolve(Type type)
        {
            return Resolve(type, new List<Type>());
        }

        object Resolve(Type type, List<Type> chain)
        {
            if (_instances.TryGetValue(type, out var cached))
                return cached;

            if (_parent != null && _parent.TryResolve(type, out var fromFeature))
                return fromFeature;

            if (chain.Contains(type))
            {
                var cycle = chain.SkipWhile(t => t != type).ToList();
                cycle.Add(type);
                throw new PickleCircularDependencyException(cycle);
            }

            chain.Add(type);
            try
            {
                var constructor = SelectConstructor(type);
                var arguments = constructor.GetParameters()
                    .Select(p => Resolve(p.ParameterType, chain))
                    .ToArray();

                var instance = constructor.Invoke(arguments);
                _instances[type] = instance;
                return instance;
            }
            finally
            {
                chain.RemoveAt(chain.Count - 1);
            }
        }

        static ConstructorInfo SelectConstructor(Type type)
        {
            var constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                .OrderByDescending(c => c.GetParameters().Length)
                .FirstOrDefault();

            if (constructor == null)
                throw new InvalidOperationException($"Type '{type.FullName}' has no public instance constructor to resolve.");

            return constructor;
        }
    }
}
