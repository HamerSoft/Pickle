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
