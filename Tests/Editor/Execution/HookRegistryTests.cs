using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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

    [PickleIgnore]
    class TaggedHooks
    {
        public static List<string> Calls = new();
        [BeforeScenario] public void Untagged() => Calls.Add("untagged");
        [BeforeScenario("ui")] public void UiOnly() => Calls.Add("ui");
        [BeforeScenario("ui", "smoke")] public void UiOrSmoke() => Calls.Add("ui-or-smoke");
        [BeforeScenario("@needs-data")] public void NeedsDataOnly() => Calls.Add("needs-data");
    }

    [PickleIgnore]
    class HooksWithADisabledMethod
    {
        public static List<string> Calls = new();
        [BeforeScenario, PickleDisabled("broken on purpose")] public void DisabledBefore() => Calls.Add("disabled-before");
        [BeforeScenario] public void LiveBefore() => Calls.Add("live-before");
    }

    [PickleIgnore, PickleDisabled("whole fixture retired")]
    class HooksWithADisabledClass
    {
        public static List<string> Calls = new();
        [BeforeScenario] public void Before() => Calls.Add("before");
        [AfterScenario] public void After() => Calls.Add("after");
    }

    [PickleIgnore]
    class FakeStepHooks
    {
        public static List<string> Calls = new();
        [BeforeStep] public void Before() => Calls.Add("before-step");
        [AfterStep] public void After() => Calls.Add("after-step");
    }

    [PickleIgnore]
    class TaggedStepHooks
    {
        public static List<string> Calls = new();
        [BeforeStep] public void Untagged() => Calls.Add("untagged");
        [BeforeStep("ui")] public void UiOnly() => Calls.Add("ui");
        [BeforeStep("ui", "smoke")] public void UiOrSmoke() => Calls.Add("ui-or-smoke");
        [BeforeStep("@needs-data")] public void NeedsDataOnly() => Calls.Add("needs-data");
    }

    [PickleIgnore]
    class FakeFeatureHooks
    {
        public static List<string> Calls = new();
        [BeforeFeature] public void Before() => Calls.Add("before-feature");
        [AfterFeature] public void After() => Calls.Add("after-feature");
    }

    [PickleIgnore]
    class TaggedFeatureHooks
    {
        public static List<string> Calls = new();
        [BeforeFeature] public void Untagged() => Calls.Add("untagged");
        [BeforeFeature("ui")] public void UiOnly() => Calls.Add("ui");
        [BeforeFeature("ui", "smoke")] public void UiOrSmoke() => Calls.Add("ui-or-smoke");
        [BeforeFeature("@needs-data")] public void NeedsDataOnly() => Calls.Add("needs-data");
    }

    [PickleIgnore]
    class OrderedHooks
    {
        public static List<string> Calls = new();
        [BeforeScenario(Order = 2)] public void Second() => Calls.Add("second");
        [BeforeScenario(Order = 1)] public void First() => Calls.Add("first");
        [BeforeScenario] public void Default() => Calls.Add("default"); // Order defaults to 0
    }

    [PickleIgnore]
    class ExpressionScopedHooks
    {
        public static List<string> Calls = new();
        [BeforeScenario(Expression = "@ui and not @slow")] public void UiButNotSlow() => Calls.Add("ui-not-slow");
    }

    [PickleIgnore]
    class ConflictingTagsAndExpressionHook
    {
        public static List<string> Calls = new();
        [BeforeScenario("ui", Expression = "@ui")] public void Conflicting() => Calls.Add("conflicting");
    }

    [PickleIgnore]
    class RunLevelHooks
    {
        public static List<string> Calls = new();
        [BeforeTestRun(Order = 2)] public void Second() => Calls.Add("second");
        [BeforeTestRun(Order = 1)] public void First() => Calls.Add("first");
        [AfterTestRun] public void After() => Calls.Add("after");
    }

    [TestFixture]
    public class HookRegistryTests
    {
        [Test]
        public void RunBeforeScenario_InvokesEveryBeforeScenarioMethod_PumpingCoroutineOnes()
        {
            FakeHooks.Calls.Clear();
            var registry = new HookRegistry();
            // A full assembly scan also reaches ConflictingTagsAndExpressionHook (a deliberately conflicting
            // fixture used by a dedicated test below) and logs its conflict - expected here too, or Unity's
            // strict unhandled-log-message check fails this unrelated test.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ConflictingTagsAndExpressionHook\\.Conflicting"));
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
            // Same as above - the filter here excludes FakeHooks specifically, not ConflictingTagsAndExpressionHook.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ConflictingTagsAndExpressionHook\\.Conflicting"));
            registry.ScanAssembly(typeof(FakeHooks).Assembly, t => t != typeof(FakeHooks));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.IsEmpty(FakeHooks.Calls);
        }

        [Test]
        public void ScanAssembly_SkipsAMethodLevelDisabledHook_ButStillRunsTheLiveOne()
        {
            HooksWithADisabledMethod.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(HooksWithADisabledMethod));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "live-before" }, HooksWithADisabledMethod.Calls);
        }

        [Test]
        public void ScanAssembly_SkipsEveryHook_OnAClassLevelDisabledType()
        {
            HooksWithADisabledClass.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(HooksWithADisabledClass));

            var before = registry.RunBeforeScenario(new ScenarioContainer());
            while (before.MoveNext()) { }
            var after = registry.RunAfterScenario(new ScenarioContainer());
            while (after.MoveNext()) { }

            Assert.IsEmpty(HooksWithADisabledClass.Calls);
        }

        [Test]
        public void HooksWithADisabledMethod_IsExcludedFromTheFilteredProductionScan()
        {
            // Regression for the final-review finding: a test-only fixture with one live, undisabled hook
            // must not leak into PickleFeatureRun's shared production registry just because it also carries
            // a disabled one.
            HooksWithADisabledMethod.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanAssembly(typeof(HooksWithADisabledMethod).Assembly, t => !t.IsDefined(typeof(PickleIgnoreAttribute), inherit: false));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.IsEmpty(HooksWithADisabledMethod.Calls);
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

        [Test]
        public void RunBeforeScenario_WithScenarioTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect()
        {
            TaggedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedHooks));

            var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
            while (e.MoveNext()) { }

            CollectionAssert.AreEquivalent(new[] { "untagged", "ui", "ui-or-smoke" }, TaggedHooks.Calls);
        }

        [Test]
        public void RunBeforeScenario_WithScenarioTags_MatchesOnTheSecondTagOfAMultiTagHook()
        {
            // RunBeforeScenario_WithScenarioTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect only proves a
            // scenario tagged ["ui"] matches UiOrSmoke's first tag. This exercises the OR semantics on the
            // *second* tag, so a regression like `hookTags[0]`/`.First()` replacing the real `Any(...)` check
            // would be caught here even though it would pass the other test.
            TaggedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedHooks));

            var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "smoke" });
            while (e.MoveNext()) { }

            CollectionAssert.Contains(TaggedHooks.Calls, "untagged");
            CollectionAssert.Contains(TaggedHooks.Calls, "ui-or-smoke");
            CollectionAssert.DoesNotContain(TaggedHooks.Calls, "ui");
            CollectionAssert.DoesNotContain(TaggedHooks.Calls, "needs-data");
        }

        [Test]
        public void RunBeforeScenario_WithNoMatchingScenarioTags_OnlyRunsTheUntaggedHooks()
        {
            TaggedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedHooks));

            var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "other" });
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "untagged" }, TaggedHooks.Calls);
        }

        [Test]
        public void RunBeforeScenario_WithNoScenarioTagsArgument_OnlyRunsTheUntaggedHooks_LikeBeforeThisFeatureExisted()
        {
            TaggedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedHooks));

            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "untagged" }, TaggedHooks.Calls);
        }

        [Test]
        public void BeforeScenarioAttribute_StripsALeadingAtFromItsTags()
        {
            var method = typeof(TaggedHooks).GetMethod(nameof(TaggedHooks.NeedsDataOnly));
            var attribute = method.GetCustomAttribute<BeforeScenarioAttribute>();
            Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
        }

        [Test]
        public void AfterScenarioAttribute_StripsALeadingAtFromItsTags()
        {
            // AfterScenarioAttribute has its own, separately-written constructor from BeforeScenarioAttribute's,
            // so the Before test above does not cover it.
            var attribute = new AfterScenarioAttribute("@needs-data");
            Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
        }

        [Test]
        public void BeforeScenarioAttribute_WithANullTagEntry_DoesNotThrow_AndKeepsTheGoodTag()
        {
            // A bad entry in the array (e.g. [BeforeScenario((string)null)]) must not NRE deep inside the
            // tag-stripping logic; it should just be skipped, leaving the other, valid tags usable.
            var attribute = new BeforeScenarioAttribute("ui", null, "");
            Assert.AreEqual(new[] { "ui" }, attribute.Tags);
        }

        [Test]
        public void AddBeforeScenario_WithANullTagEntry_DoesNotThrow_AndStillFiltersOnTheGoodTag()
        {
            FakeHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddBeforeScenario(typeof(FakeHooks).GetMethod(nameof(FakeHooks.Before)), new[] { "ui", null });

            var miss = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "other" });
            while (miss.MoveNext()) { }
            Assert.IsEmpty(FakeHooks.Calls);

            var hit = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
            while (hit.MoveNext()) { }
            Assert.AreEqual(new[] { "before" }, FakeHooks.Calls);
        }

        [Test]
        public void AddBeforeScenario_WithExplicitTags_OnlyRunsWhenAScenarioTagMatches()
        {
            FakeHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddBeforeScenario(typeof(FakeHooks).GetMethod(nameof(FakeHooks.Before)), new[] { "ui" });

            var miss = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "other" });
            while (miss.MoveNext()) { }
            Assert.IsEmpty(FakeHooks.Calls);

            var hit = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
            while (hit.MoveNext()) { }
            Assert.AreEqual(new[] { "before" }, FakeHooks.Calls);
        }

        // ---- BeforeStep/AfterStep ----

        [Test]
        public void RunBeforeStep_InvokesEveryBeforeStepMethod()
        {
            FakeStepHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(FakeStepHooks));

            var e = registry.RunBeforeStep(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "before-step" }, FakeStepHooks.Calls);
        }

        [Test]
        public void RunAfterStep_RunsEveryAfterStepMethod_EvenWhenAnEarlierOneThrows()
        {
            FakeStepHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddAfterStep(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingAfter)));
            registry.AddAfterStep(typeof(FakeStepHooks).GetMethod(nameof(FakeStepHooks.After)));

            var e = registry.RunAfterStep(new ScenarioContainer());
            Assert.Throws<System.InvalidOperationException>(() => { while (e.MoveNext()) { } });

            Assert.AreEqual(new[] { "after-step" }, FakeStepHooks.Calls, "a failing after-step hook must not stop the next one");
        }

        [Test]
        public void RunBeforeStep_RethrowsAHooksOwnException_NotAReflectionWrapper()
        {
            var registry = new HookRegistry();
            registry.AddBeforeStep(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingBefore)));

            var thrown = Assert.Throws<System.InvalidOperationException>(() =>
            {
                var e = registry.RunBeforeStep(new ScenarioContainer());
                while (e.MoveNext()) { }
            });
            Assert.AreEqual("before boom", thrown.Message);
        }

        [Test]
        public void RunBeforeStep_WithScenarioTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect()
        {
            TaggedStepHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedStepHooks));

            var e = registry.RunBeforeStep(new ScenarioContainer(), new[] { "ui" });
            while (e.MoveNext()) { }

            CollectionAssert.AreEquivalent(new[] { "untagged", "ui", "ui-or-smoke" }, TaggedStepHooks.Calls);
        }

        [Test]
        public void RunBeforeStep_WithNoMatchingScenarioTags_OnlyRunsTheUntaggedHooks()
        {
            TaggedStepHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedStepHooks));

            var e = registry.RunBeforeStep(new ScenarioContainer(), new[] { "other" });
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "untagged" }, TaggedStepHooks.Calls);
        }

        [Test]
        public void BeforeStepAttribute_StripsALeadingAtFromItsTags()
        {
            var method = typeof(TaggedStepHooks).GetMethod(nameof(TaggedStepHooks.NeedsDataOnly));
            var attribute = method.GetCustomAttribute<BeforeStepAttribute>();
            Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
        }

        [Test]
        public void AfterStepAttribute_StripsALeadingAtFromItsTags()
        {
            var attribute = new AfterStepAttribute("@needs-data");
            Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
        }

        [Test]
        public void AddBeforeStep_WithExplicitTags_OnlyRunsWhenAScenarioTagMatches()
        {
            FakeStepHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddBeforeStep(typeof(FakeStepHooks).GetMethod(nameof(FakeStepHooks.Before)), new[] { "ui" });

            var miss = registry.RunBeforeStep(new ScenarioContainer(), new[] { "other" });
            while (miss.MoveNext()) { }
            Assert.IsEmpty(FakeStepHooks.Calls);

            var hit = registry.RunBeforeStep(new ScenarioContainer(), new[] { "ui" });
            while (hit.MoveNext()) { }
            Assert.AreEqual(new[] { "before-step" }, FakeStepHooks.Calls);
        }

        // ---- BeforeFeature/AfterFeature ----

        [Test]
        public void RunBeforeFeature_InvokesEveryBeforeFeatureMethod()
        {
            FakeFeatureHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(FakeFeatureHooks));

            var e = registry.RunBeforeFeature(new ScenarioContainer());
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "before-feature" }, FakeFeatureHooks.Calls);
        }

        [Test]
        public void RunAfterFeature_RunsEveryAfterFeatureMethod_EvenWhenAnEarlierOneThrows()
        {
            FakeFeatureHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddAfterFeature(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingAfter)));
            registry.AddAfterFeature(typeof(FakeFeatureHooks).GetMethod(nameof(FakeFeatureHooks.After)));

            var e = registry.RunAfterFeature(new ScenarioContainer());
            Assert.Throws<System.InvalidOperationException>(() => { while (e.MoveNext()) { } });

            Assert.AreEqual(new[] { "after-feature" }, FakeFeatureHooks.Calls, "a failing after-feature hook must not stop the next one");
        }

        [Test]
        public void RunBeforeFeature_RethrowsAHooksOwnException_NotAReflectionWrapper()
        {
            var registry = new HookRegistry();
            registry.AddBeforeFeature(typeof(ExplicitHooks).GetMethod(nameof(ExplicitHooks.ThrowingBefore)));

            var thrown = Assert.Throws<System.InvalidOperationException>(() =>
            {
                var e = registry.RunBeforeFeature(new ScenarioContainer());
                while (e.MoveNext()) { }
            });
            Assert.AreEqual("before boom", thrown.Message);
        }

        [Test]
        public void RunBeforeFeature_WithFeatureTags_RunsUntaggedHooks_AndHooksWhoseTagsIntersect()
        {
            TaggedFeatureHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedFeatureHooks));

            var e = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "ui" });
            while (e.MoveNext()) { }

            CollectionAssert.AreEquivalent(new[] { "untagged", "ui", "ui-or-smoke" }, TaggedFeatureHooks.Calls);
        }

        [Test]
        public void RunBeforeFeature_WithNoMatchingFeatureTags_OnlyRunsTheUntaggedHooks()
        {
            TaggedFeatureHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(TaggedFeatureHooks));

            var e = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "other" });
            while (e.MoveNext()) { }

            Assert.AreEqual(new[] { "untagged" }, TaggedFeatureHooks.Calls);
        }

        [Test]
        public void BeforeFeatureAttribute_StripsALeadingAtFromItsTags()
        {
            var method = typeof(TaggedFeatureHooks).GetMethod(nameof(TaggedFeatureHooks.NeedsDataOnly));
            var attribute = method.GetCustomAttribute<BeforeFeatureAttribute>();
            Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
        }

        [Test]
        public void AfterFeatureAttribute_StripsALeadingAtFromItsTags()
        {
            var attribute = new AfterFeatureAttribute("@needs-data");
            Assert.AreEqual(new[] { "needs-data" }, attribute.Tags);
        }

        [Test]
        public void AddBeforeFeature_WithExplicitTags_OnlyRunsWhenAFeatureTagMatches()
        {
            FakeFeatureHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddBeforeFeature(typeof(FakeFeatureHooks).GetMethod(nameof(FakeFeatureHooks.Before)), new[] { "slow" });

            var miss = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "other" });
            while (miss.MoveNext()) { }
            Assert.IsEmpty(FakeFeatureHooks.Calls);

            var hit = registry.RunBeforeFeature(new ScenarioContainer(), new[] { "slow" });
            while (hit.MoveNext()) { }
            Assert.AreEqual(new[] { "before-feature" }, FakeFeatureHooks.Calls);
        }

        [Test]
        public void RunBeforeScenario_RunsHooksInOrderAscending_RegardlessOfDeclarationOrder()
        {
            OrderedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(OrderedHooks));
            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }
            Assert.AreEqual(new[] { "default", "first", "second" }, OrderedHooks.Calls);
        }

        [Test]
        public void AddBeforeScenario_ExplicitOrderParameter_IsHonored()
        {
            OrderedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddBeforeScenario(typeof(OrderedHooks).GetMethod(nameof(OrderedHooks.Second)), order: 1);
            registry.AddBeforeScenario(typeof(OrderedHooks).GetMethod(nameof(OrderedHooks.First)), order: 2);
            var e = registry.RunBeforeScenario(new ScenarioContainer());
            while (e.MoveNext()) { }
            Assert.AreEqual(new[] { "second", "first" }, OrderedHooks.Calls); // Second has order:1, runs first
        }

        [Test]
        public void RunBeforeScenario_ExpressionScopedHook_RunsOnlyWhenTheExpressionIsSatisfied()
        {
            ExpressionScopedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(ExpressionScopedHooks));

            var matching = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
            while (matching.MoveNext()) { }
            Assert.AreEqual(new[] { "ui-not-slow" }, ExpressionScopedHooks.Calls);

            ExpressionScopedHooks.Calls.Clear();
            var nonMatching = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui", "slow" });
            while (nonMatching.MoveNext()) { }
            CollectionAssert.IsEmpty(ExpressionScopedHooks.Calls);
        }

        [Test]
        public void ScanType_AHookWithBothTagsAndExpression_LogsAndIsNeverRegistered()
        {
            ConflictingTagsAndExpressionHook.Calls.Clear();
            var registry = new HookRegistry();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ConflictingTagsAndExpressionHook\\.Conflicting"));
            registry.ScanType(typeof(ConflictingTagsAndExpressionHook));

            var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
            while (e.MoveNext()) { }
            CollectionAssert.IsEmpty(ConflictingTagsAndExpressionHook.Calls, "a Tags+Expression conflict must never register the hook");
        }

        [Test]
        public void AddBeforeScenario_ExplicitExpressionParameter_IsHonored()
        {
            ExpressionScopedHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.AddBeforeScenario(typeof(ExpressionScopedHooks).GetMethod(nameof(ExpressionScopedHooks.UiButNotSlow)),
                expression: "@ui and not @slow");
            var e = registry.RunBeforeScenario(new ScenarioContainer(), new[] { "ui" });
            while (e.MoveNext()) { }
            Assert.AreEqual(new[] { "ui-not-slow" }, ExpressionScopedHooks.Calls);
        }

        [Test]
        public void RunBeforeTestRun_RunsHooksInOrderAscending()
        {
            RunLevelHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(RunLevelHooks));
            var e = registry.RunBeforeTestRun(new ScenarioContainer());
            while (e.MoveNext()) { }
            Assert.AreEqual(new[] { "first", "second" }, RunLevelHooks.Calls);
        }

        [Test]
        public void RunAfterTestRun_RunsTheAfterTestRunHook()
        {
            RunLevelHooks.Calls.Clear();
            var registry = new HookRegistry();
            registry.ScanType(typeof(RunLevelHooks));
            var e = registry.RunAfterTestRun(new ScenarioContainer());
            while (e.MoveNext()) { }
            Assert.AreEqual(new[] { "after" }, RunLevelHooks.Calls);
        }
    }
}
