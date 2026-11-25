using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class PickleTagFilterTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void Matches_NoExpressionSet_AlwaysMatches()
        {
            Assert.IsTrue(PickleTagFilter.Matches(new[] { "anything" }));
            Assert.IsTrue(PickleTagFilter.Matches(Array.Empty<string>()));
        }

        [Test]
        public void Matches_UsesTheSetExpression()
        {
            PickleTagFilter.Expression = "@smoke and not @slow";
            Assert.IsTrue(PickleTagFilter.Matches(new[] { "smoke" }));
            Assert.IsFalse(PickleTagFilter.Matches(new[] { "smoke", "slow" }));
        }
    }
}
