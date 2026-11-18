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

    class NeedsFeatureContainer
    {
        public FeatureContainer Features;
        public NeedsFeatureContainer(FeatureContainer f) => Features = f;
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
        public void Resolve_WithAFeatureContainerParent_ReturnsWhatTheFeatureContainerHasRegistered()
        {
            var feature = new FeatureContainer();
            var seeded = new PlayerContext();
            feature.Register(seeded);
            var container = new ScenarioContainer(feature);

            Assert.AreSame(seeded, container.Resolve(typeof(PlayerContext)));
        }

        [Test]
        public void Resolve_PrefersThisScenariosOwnRegistration_OverTheFeatureContainers()
        {
            var feature = new FeatureContainer();
            feature.Register(new PlayerContext());
            var container = new ScenarioContainer(feature);
            var ownInstance = new PlayerContext();
            container.Register(ownInstance);

            Assert.AreSame(ownInstance, container.Resolve(typeof(PlayerContext)));
        }

        [Test]
        public void Resolve_WithAFeatureContainerParent_ButNothingRegisteredForTheType_StillConstructsFreshLikeToday()
        {
            var container = new ScenarioContainer(new FeatureContainer());
            var steps = (InventorySteps)container.Resolve(typeof(InventorySteps));
            Assert.AreSame(container.Resolve(typeof(PlayerContext)), steps.Player);
        }

        [Test]
        public void Resolve_InjectsTheFeatureContainerItself_IntoAClassThatAsksForIt()
        {
            var feature = new FeatureContainer();
            var container = new ScenarioContainer(feature);
            var steps = (NeedsFeatureContainer)container.Resolve(typeof(NeedsFeatureContainer));
            Assert.AreSame(feature, steps.Features);
        }

        [Test]
        public void Resolve_WithNoFeatureContainerParent_StillConstructsAFreshEmptyFeatureContainer_WhenAskedForOne()
        {
            // No parent means Resolve falls through to its normal "construct fresh" path for FeatureContainer like
            // any other type - FeatureContainer has an implicit public parameterless constructor, so this succeeds
            // with an empty, throwaway instance rather than throwing. Harmless: nothing else ever sees it.
            var container = new ScenarioContainer();
            var steps = (NeedsFeatureContainer)container.Resolve(typeof(NeedsFeatureContainer));
            Assert.IsNotNull(steps.Features);
        }

        [Test]
        public void Resolve_ThrowsPickleCircularDependencyException_OnACycle()
        {
            var container = new ScenarioContainer();
            Assert.Throws<PickleCircularDependencyException>(() => container.Resolve(typeof(CycleA)));
        }
    }
}
