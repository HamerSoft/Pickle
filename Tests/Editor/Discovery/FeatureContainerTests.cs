using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    [TestFixture]
    public class FeatureContainerTests
    {
        [Test]
        public void Register_SeedsAnInstance_ThatTryResolveThenReturns()
        {
            var container = new FeatureContainer();
            var seeded = new PlayerContext();
            container.Register(seeded);

            Assert.IsTrue(container.TryResolve(typeof(PlayerContext), out var resolved));
            Assert.AreSame(seeded, resolved);
        }

        [Test]
        public void TryResolve_WithNothingRegisteredForTheType_ReturnsFalse_AndNeverConstructsAnything()
        {
            var container = new FeatureContainer();
            Assert.IsFalse(container.TryResolve(typeof(PlayerContext), out var resolved));
            Assert.IsNull(resolved);
        }
    }
}
