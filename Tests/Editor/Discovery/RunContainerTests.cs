using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class RunContainerTests
    {
        [Test]
        public void TryResolve_NothingRegistered_ReturnsFalse()
        {
            var container = new RunContainer();
            Assert.IsFalse(container.TryResolve(typeof(string), out _));
        }

        [Test]
        public void TryResolve_ARegisteredInstance_ReturnsItUnchanged()
        {
            var container = new RunContainer();
            container.Register("hello");
            Assert.IsTrue(container.TryResolve(typeof(string), out var instance));
            Assert.AreEqual("hello", instance);
        }
    }
}
