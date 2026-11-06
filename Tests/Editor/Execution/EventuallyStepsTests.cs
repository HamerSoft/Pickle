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
    }
}
