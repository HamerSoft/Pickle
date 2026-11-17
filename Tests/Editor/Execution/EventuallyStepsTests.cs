using System;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution.BuiltInSteps;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    class FakeClock : IStepClock
    {
        public float Now { get; set; }
    }

    class FlakyThenPassingSteps
    {
        public static int Attempts;
        [Then(@"^the gate opens$")] public void Check() { Attempts++; if (Attempts < 3) throw new AssertionException("not yet"); }
    }

    class AlwaysFailingSteps
    {
        [Then(@"^always fails$")] public void Check() => throw new AssertionException("never passes");
    }

    /// <summary>Counts <see cref="Match"/> calls, to pin how many times Eventually's retry loop re-matches the inner step text.</summary>
    class CountingStepRegistry : StepRegistry
    {
        public int MatchCalls;

        public override StepBinding Match(string stepText)
        {
            MatchCalls++;
            return base.Match(stepText);
        }
    }

    [TestFixture]
    public class EventuallyStepsTests
    {
        [Test]
        public void Eventually_RetriesUntilInnerStepPasses()
        {
            FlakyThenPassingSteps.Attempts = 0;
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(FlakyThenPassingSteps).Assembly);
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

            var e = steps.Eventually("the gate opens", 5);
            while (e.MoveNext()) clock.Now += 0.1f;

            Assert.AreEqual(3, FlakyThenPassingSteps.Attempts);
        }

        [Test]
        public void Eventually_MatchesTheInnerStepBindingOnlyOnce_AcrossMultipleRetries()
        {
            FlakyThenPassingSteps.Attempts = 0;
            var registry = new CountingStepRegistry();
            registry.ScanAssembly(typeof(FlakyThenPassingSteps).Assembly);
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

            var e = steps.Eventually("the gate opens", 5);
            while (e.MoveNext()) clock.Now += 0.1f;

            Assert.AreEqual(3, FlakyThenPassingSteps.Attempts, "sanity check: the inner step actually retried");
            Assert.AreEqual(1, registry.MatchCalls);
        }

        [Test]
        public void Eventually_DecoratesAMissingInnerStep_WithASnippetForTheInnerTextAndThenKeyword()
        {
            var registry = new StepRegistry(); // nothing scanned
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

            var thrown = Assert.Throws<PickleMissingStepException>(() =>
            {
                var e = steps.Eventually("the gate is 5 percent open", 5);
                while (e.MoveNext()) { }
            });

            StringAssert.Contains("[Then(\"the gate is {int} percent open\")]", thrown.Message);
        }

        [Test]
        public void Eventually_ThrowsTimeoutException_WhenInnerStepNeverPasses()
        {
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(AlwaysFailingSteps).Assembly);
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

            Assert.Throws<TimeoutException>(() =>
            {
                var e = steps.Eventually("always fails", 1);
                while (e.MoveNext()) clock.Now += 0.5f;
            });
        }

        [Test]
        public void Eventually_PumpsACoroutineInnerStep_AndRetriesWhenItFailsPartWay()
        {
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(EventuallyFixtureCheckingSteps).Assembly);
            var container = new ScenarioContainer();
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, container, clock);

            var e = steps.Eventually("the eventually-fixture coroutine check passes on attempt 3", 5);
            while (e.MoveNext()) clock.Now += 0.1f;

            var context = (EventuallyFixtureContext)container.Resolve(typeof(EventuallyFixtureContext));
            Assert.AreEqual(3, context.CoroutineAttempts);
        }

        [Test]
        public void Eventually_RetriesWhenANestedCoroutineInsideTheInnerStepFails()
        {
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(EventuallyFixtureCheckingSteps).Assembly);
            var container = new ScenarioContainer();
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, container, clock);

            var e = steps.Eventually("the eventually-fixture nested check passes on attempt 3", 5);
            while (e.MoveNext())
            {
                Assert.IsNotInstanceOf<System.Collections.IEnumerator>(e.Current, "nested coroutines are pumped, not handed on");
                clock.Now += 0.1f;
            }

            var context = (EventuallyFixtureContext)container.Resolve(typeof(EventuallyFixtureContext));
            Assert.AreEqual(3, context.NestedAttempts);
        }

        [Test]
        public void Eventually_TimesOut_WhenACoroutineInnerStepKeepsFailingPartWay()
        {
            var registry = new StepRegistry(); registry.ScanAssembly(typeof(EventuallyFixtureCheckingSteps).Assembly);
            var clock = new FakeClock();
            var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

            var thrown = Assert.Throws<TimeoutException>(() =>
            {
                var e = steps.Eventually("the eventually-fixture coroutine check passes on attempt 1000", 1);
                while (e.MoveNext()) clock.Now += 0.25f;
            });
            Assert.IsInstanceOf<AssertionException>(thrown.InnerException);
        }

        [Test]
        public void UnityStepClock_AdvancesInEditMode_WithoutAGameLoop()
        {
            // Time.time stands still inside a synchronous EditMode test; an Eventually timeout measured with it
            // would never fire.
            var clock = new UnityStepClock();
            var start = clock.Now;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 100) { }
            Assert.Greater(clock.Now, start);
        }
    }
}
