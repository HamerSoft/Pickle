using System.Collections;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    /// <summary>Scenario-scoped shared state for the Eventually regression tests. Records every instance created.</summary>
    class EventuallyFixtureContext
    {
        public static readonly List<EventuallyFixtureContext> Instances = new List<EventuallyFixtureContext>();

        public bool Primed;
        public int CoroutineAttempts;

        public EventuallyFixtureContext() => Instances.Add(this);
    }

    class EventuallyFixturePrimingSteps
    {
        readonly EventuallyFixtureContext m_Context;
        public EventuallyFixturePrimingSteps(EventuallyFixtureContext context) => m_Context = context;

        [Given(@"^the eventually-fixture context is primed$")]
        public void Prime() => m_Context.Primed = true;

        [Then(@"^the eventually-fixture coroutine check ran (\d+) times$")]
        public void CoroutineRan(int times) => Assert.AreEqual(times, m_Context.CoroutineAttempts);
    }

    class EventuallyFixtureCheckingSteps
    {
        readonly EventuallyFixtureContext m_Context;
        public EventuallyFixtureCheckingSteps(EventuallyFixtureContext context) => m_Context = context;

        [Then(@"^the eventually-fixture context reads primed$")]
        public void ReadsPrimed() => Assert.IsTrue(m_Context.Primed, "context was not primed");

        /// <summary>A coroutine inner step: its body (and so its failure) only happens if Eventually pumps it.</summary>
        [Then(@"^the eventually-fixture coroutine check passes on attempt (\d+)$")]
        public IEnumerator PassesOnAttempt(int attempt)
        {
            m_Context.CoroutineAttempts++;
            yield return null;
            if (m_Context.CoroutineAttempts < attempt)
                throw new AssertionException("attempt " + m_Context.CoroutineAttempts + " is too early");
        }
    }
}
