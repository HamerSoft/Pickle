using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class PickleFeatureRunTests
    {
        [Test]
        public void Registry_ExcludesStepsFromAPickleIgnoredType_EvenThoughTheyCarryRealStepAttributes()
        {
            var assembly = EmitAssemblyWithOneIgnoredAndOneLiveStepClass();
            var run = new PickleFeatureRun("F", assembly);

            Assert.IsFalse(run.Registry.Bindings.Any(b => b.DeclaringType.Name == "IgnoredSteps"));
            Assert.IsTrue(run.Registry.Bindings.Any(b => b.DeclaringType.Name == "LiveSteps"));
        }

        [Test]
        public void MarkScenarioStarted_WithNoScheduledCountSet_AlwaysReportsFirst()
        {
            var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
            Assert.IsTrue(run.MarkScenarioStarted());
            Assert.IsTrue(run.MarkScenarioStarted(), "no ScheduledCount: every call is treated as first, by design");
        }

        [Test]
        public void MarkScenarioStarted_WithAScheduledCountSet_OnlyTheFirstCallReportsFirst()
        {
            var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
            run.SetScheduledCount(2);
            Assert.IsTrue(run.MarkScenarioStarted());
            Assert.IsFalse(run.MarkScenarioStarted());
        }

        [Test]
        public void MarkScenarioFinished_WithAScheduledCountSet_OnlyReportsLastOnceTheCountIsReached()
        {
            var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
            run.SetScheduledCount(2);
            Assert.IsFalse(run.MarkScenarioFinished());
            Assert.IsTrue(run.MarkScenarioFinished());
        }

        [Test]
        public void SetScheduledCount_ResetsBothCounters()
        {
            var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
            run.SetScheduledCount(1);
            run.MarkScenarioStarted();
            run.MarkScenarioFinished();

            run.SetScheduledCount(1); // simulates a second RunStarted against a reused instance
            Assert.IsTrue(run.MarkScenarioStarted(), "counters must be back at zero");
        }

        [Test]
        public void FeatureContainer_ReturnsTheSameInstance_OnRepeatedAccess()
        {
            var run = new PickleFeatureRun("F", typeof(PickleFeatureRunTests).Assembly);
            Assert.AreSame(run.FeatureContainer, run.FeatureContainer);
        }

#if UNITY_7000_0_OR_NEWER
        [Test]
        public void ClearCacheOnCodeReload_EmptiesTheSharedCache()
        {
            var assembly = EmitAssemblyWithOneIgnoredAndOneLiveStepClass();
            _ = new PickleFeatureRun("F", assembly).Registry; // populates PickleFeatureRun.Cache for this assembly

            var cacheField = typeof(PickleFeatureRun).GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static);
            var cache = (System.Collections.IDictionary)cacheField.GetValue(null);
            Assert.Greater(cache.Count, 0, "sanity check: the cache was actually populated");

            var clear = typeof(PickleFeatureRun).GetMethod("ClearCacheOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
            clear.Invoke(null, null);

            Assert.AreEqual(0, cache.Count);
        }
#endif

        static Assembly EmitAssemblyWithOneIgnoredAndOneLiveStepClass()
        {
            var name = new AssemblyName("PickleDynamicIgnore_" + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule(name.Name);

            DefineStepClass(module, "IgnoredSteps", "^an ignored step$", typeof(PickleIgnoreAttribute));
            DefineStepClass(module, "LiveSteps", "^a live step$", null);

            return assembly;
        }

        static void DefineStepClass(ModuleBuilder module, string typeName, string pattern, Type classAttribute)
        {
            var type = module.DefineType(typeName, TypeAttributes.Public | TypeAttributes.Class);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            if (classAttribute != null)
                type.SetCustomAttribute(new CustomAttributeBuilder(classAttribute.GetConstructor(Type.EmptyTypes), Array.Empty<object>()));

            var method = type.DefineMethod("Step", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            method.GetILGenerator().Emit(OpCodes.Ret);
            var given = typeof(GivenAttribute).GetConstructor(new[] { typeof(string) });
            method.SetCustomAttribute(new CustomAttributeBuilder(given, new object[] { pattern }));

            type.CreateType();
        }
    }
}
