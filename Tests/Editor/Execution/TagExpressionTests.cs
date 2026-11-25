using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class TagExpressionTests
    {
        static bool Eval(string expression, params string[] tags) => TagExpression.Parse(expression)(tags);

        [TestCase("ui", new[] { "ui" }, true)]
        [TestCase("ui", new[] { "smoke" }, false)]
        [TestCase("@ui", new[] { "ui" }, true)] // leading @ accepted and stripped, same as every other tag entry point
        public void Parse_ABareTag_MatchesExactly(string expression, string[] tags, bool expected) =>
            Assert.AreEqual(expected, Eval(expression, tags));

        [Test]
        public void Parse_And_RequiresBothTags()
        {
            Assert.IsTrue(Eval("@ui and @smoke", "ui", "smoke"));
            Assert.IsFalse(Eval("@ui and @smoke", "ui"));
        }

        [Test]
        public void Parse_Or_RequiresEitherTag()
        {
            Assert.IsTrue(Eval("@ui or @smoke", "smoke"));
            Assert.IsFalse(Eval("@ui or @smoke", "slow"));
        }

        [Test]
        public void Parse_Not_NegatesTheOperand()
        {
            Assert.IsTrue(Eval("not @slow", "ui"));
            Assert.IsFalse(Eval("not @slow", "slow"));
        }

        [Test]
        public void Parse_OrBindsLooserThanAnd_WithNoParens()
        {
            // "@a and @b or @c" means "(@a and @b) or @c", matching Cucumber's own precedence.
            Assert.IsTrue(Eval("@a and @b or @c", "c"));
            Assert.IsFalse(Eval("@a and @b or @c", "a"));
        }

        [Test]
        public void Parse_ParensOverridePrecedence()
        {
            Assert.IsTrue(Eval("@a and (@b or @c)", "a", "c"));
            Assert.IsFalse(Eval("@a and (@b or @c)", "a"));
        }

        [Test]
        public void Parse_KeywordsAreCaseInsensitive_TagsStayCaseSensitive()
        {
            Assert.IsTrue(Eval("@ui AND @smoke", "ui", "smoke"));
            Assert.IsFalse(Eval("@UI", "ui")); // the Cucumber tag-expression spec's own split: keywords only
        }

        [TestCase("@a and")]
        [TestCase("(@a")]
        [TestCase("")]
        [TestCase("@a @b")]
        public void Parse_MalformedExpression_ThrowsPickleTagExpressionExceptionNamingIt(string expression)
        {
            var ex = Assert.Throws<PickleTagExpressionException>(() => TagExpression.Parse(expression));
            StringAssert.Contains(expression, ex.Message);
        }
    }
}
