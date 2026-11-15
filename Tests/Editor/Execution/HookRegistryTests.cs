using System.Collections;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    [PickleIgnore]
    class FakeHooks
    {
        public static List<string> Calls = new();
        [BeforeScenario] public void Before() => Calls.Add("before");
        [BeforeScenario] public IEnumerator BeforeThatWaits() { Calls.Add("before-wait-start"); yield return null; Calls.Add("before-wait-end"); }
        [AfterScenario] public void After() => Calls.Add("after");
    }

    [PickleIgnore]
    class HooksWithADisabledMethod
    {
        public static List<string> Calls = new();
        [BeforeScenario, PickleDisabled("broken on purpose")] public void DisabledBefore() => Calls.Add("disabled-before");
        [BeforeScenario] public void LiveBefore() => Calls.Add("live-before");
    }

    [PickleIgnore, PickleDisabled("whole fixture retired")]
    class HooksWithADisabledClass
    {
        public static List<string> Calls = new();
        [BeforeScenario] public void Before() => Calls.Add("before");
        [AfterScenario] public void After() => Calls.Add("after");
    }

    [TestFixture]
    public class HookRegistryTests
    {
        [Test]
        public void RunBeforeScenario_InvokesEveryBeforeScenarioMethod_PumpingCoroutineOnes()
        {
            FakeHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanAssembly(typeof(FakeHooks).Assembly);

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.Contains("before", FakeHooks.Calls);
            Assert.AreEqual(new[] { "before", "before-wait-start", "before-wait-end" }, FakeHooks.Calls);
        }

        [Test]
        public void ScanAssembly_WithAnIncludeTypeFilter_ExcludesHooksFromFilteredOutTypes()
        {
            FakeHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanAssembly(typeof(FakeHooks).Assembly, t => t != typeof(FakeHooks));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.IsEmpty(FakeHooks.Calls);
        }

        [Test]
        public void ScanAssembly_SkipsAMethodLevelDisabledHook_ButStillRunsTheLiveOne()
        {
            HooksWithADisabledMethod.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(HooksWithADisabledMethod));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "live-before" }, HooksWithADisabledMethod.Calls);
        }

        [Test]
        public void ScanAssembly_SkipsEveryHook_OnAClassLevelDisabledType()
        {
            HooksWithADisabledClass.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(HooksWithADisabledClass));

            var before = registry.RunBeforeScenario(new ScenarioContainer());
            while (before.MoveNext()) { }
            var after = registry.RunAfterScenario(new ScenarioContainer());
            while (after.MoveNext()) { }

            Assert.IsEmpty(HooksWithADisabledClass.Calls);
        }

        [Test]
        public void HooksWithADisabledMethod_IsExcludedFromTheFilteredProductionScan()
        {
            // Regression for the final-review finding: a test-only fixture with one live, undisabled hook
            // must not leak into PickleFeatureRun's shared production registry just because it also carries
            // a disabled one.
            HooksWithADisabledMethod.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanAssembly(typeof(HooksWithADisabledMethod).Assembly, t => !t.IsDefined(typeof(PickleIgnoreAttribute), inherit: false));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.IsEmpty(HooksWithADisabledMethod.Calls);
        }

        [Test]
        public void RunBeforeScenario_RethrowsAHooksOwnException_NotAReflectionWrapper()
        {
            var registry = new HookRegistry();
            registry.AddBeforeScenario(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingBefore)));

            var thrown = Assert.Throws<System.InvalidOperationException>(() =>
            {
                var e = registry.RunBeforeScenario(new ScenarioContainer());
                while (e.MoveNext()) { }
            });
            Assert.AreEqual("before boom", thrown.Message);
        }
    }
}
