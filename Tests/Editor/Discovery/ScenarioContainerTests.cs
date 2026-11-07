using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class PlayerContext { }

    class InventorySteps
    {
        public PlayerContext Player;
        public InventorySteps(PlayerContext p) => Player = p;
    }

    class NeedsContainer
    {
        public ScenarioContainer Container;
        public NeedsContainer(ScenarioContainer c) => Container = c;
    }

    class CycleA { public CycleA(CycleB b) { } }
    class CycleB { public CycleB(CycleA a) { } }

    [TestFixture]
    public class ScenarioContainerTests
    {
        [Test]
        public void Resolve_ReturnsSameInstance_ForRepeatedRequests()
        {
            var container = new ScenarioContainer();
            var first = container.Resolve(typeof(PlayerContext));
            var second = container.Resolve(typeof(PlayerContext));
            Assert.AreSame(first, second);
        }

        [Test]
        public void Resolve_InjectsDependencyIntoConstructor()
        {
            var container = new ScenarioContainer();
            var steps = (InventorySteps)container.Resolve(typeof(InventorySteps));
            Assert.AreSame(container.Resolve(typeof(PlayerContext)), steps.Player);
        }

        [Test]
        public void Register_SeedsAnExistingInstance()
        {
            var container = new ScenarioContainer();
            var seeded = new PlayerContext();
            container.Register(seeded);
            Assert.AreSame(seeded, container.Resolve(typeof(PlayerContext)));
        }

        [Test]
        public void Resolve_ReturnsTheContainerItself_WhenAskedForAScenarioContainer()
        {
            var container = new ScenarioContainer();
            Assert.AreSame(container, container.Resolve(typeof(ScenarioContainer)));
        }

        [Test]
        public void Resolve_InjectsTheContainerItself_IntoAStepClassThatAsksForIt()
        {
            var container = new ScenarioContainer();
            var steps = (NeedsContainer)container.Resolve(typeof(NeedsContainer));
            Assert.AreSame(container, steps.Container);
        }

        [Test]
        public void Resolve_ThrowsPickleCircularDependencyException_OnACycle()
        {
            var container = new ScenarioContainer();
            Assert.Throws<PickleCircularDependencyException>(() => container.Resolve(typeof(CycleA)));
        }
    }
}
