using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using UnityEditor.Compilation;
using Assembly = System.Reflection.Assembly;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    // Abstract on purpose: NUnit's DefaultSuiteBuilder skips abstract (non-static) classes during real test
    // discovery, so this marker is only ever built by these tests calling BuildFrom directly. A concrete marker
    // here would make the real test run build suites for this assembly's own fixture .feature files (including the
    // deliberately malformed one), which would show up as extra, failing tests.
    [GherkinSuite] abstract class MarkerForTest { }

    enum Color { Red, Green, Blue }

    // Deliberately NOT [PickleIgnore]: this fixture must be picked up by the real production scan
    // PickleFeatureRun.For performs on this assembly, proving the {swatch} pattern compiles and runs end to end.
    // Named "swatch", not "color": "color" became a true built-in Cucumber Expression parameter type (ADR 0037),
    // and this fixture's own Color enum (a local test-only type) must not collide with that reserved name.
    class ColorParameterTypeSteps
    {
        public static Color? Captured;

        [ParameterType("swatch", @"red|green|blue")]
        private static Color ParseColor(string value) => (Color)Enum.Parse(typeof(Color), value, ignoreCase: true);

        [Given("the light turns {swatch}")]
        public void TheLightTurns(Color color) => Captured = color;
    }

    class SharedSceneLoader { public int LoadCount; }

    // Deliberately NOT [PickleIgnore], same reasoning as ColorParameterTypeSteps above: BuildFeatureSuite's
    // PickleFeatureRun always scans the real markerType.Assembly for its HookRegistry/StepRegistry (there is no
    // way to hand it a pre-built one), so proving the real end-to-end pipeline requires real attribute discovery.
    // Both hooks are untagged, so they also fire for every *other* feature built anywhere else in this assembly's
    // tests - harmless (each feature gets its own FeatureContainer; nothing else asserts on EndToEndFeatureHooks.Calls
    // or uses the step text "the scene is loaded"), but worth knowing before adding an unrelated feature/test here.
    class EndToEndFeatureHooks
    {
        public static List<string> Calls = new();
        private readonly FeatureContainer _features;
        public EndToEndFeatureHooks(FeatureContainer features) => _features = features;

        [BeforeFeature]
        public void Before()
        {
            Calls.Add("before-feature");
            _features.Register(new SharedSceneLoader { LoadCount = 1 });
        }

        [AfterFeature] public void After() => Calls.Add("after-feature");
    }

    class SceneLoaderSteps
    {
        private readonly SharedSceneLoader _loader;
        public SceneLoaderSteps(SharedSceneLoader loader) => _loader = loader;

        [Given("the scene is loaded")]
        public void SceneIsLoaded() => EndToEndFeatureHooks.Calls.Add("saw-load-count:" + _loader.LoadCount);
    }

    public class GherkinSuiteAttributeTests
    {
        [TearDown]
        public void TearDown() => PickleTagFilter.Expression = null;

        [Test]
        public void BuildFrom_ReturnsOneSuitePerFeatureFile_WithOneTestPerScenario()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  Scenario: One\n    Given step one\n  Scenario: Two\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var suite = suites.Single(s => s.Name == "F");
                Assert.AreEqual(2, suite.Tests.Count);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_ProducesAFailingPlaceholderTest_ForAMalformedFeatureFile()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly, "not: valid gherkin {{{");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                Assert.IsTrue(suites.Any(s => s.Tests.Count == 1)); // one failing "parse error" test, not a thrown exception
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AFeatureLessFile_ContributesAnEmptySuite_AlongsideOtherFiles_WithNoFailingTests()
        {
            var featureLessPath = WriteTempFeature(typeof(MarkerForTest).Assembly, "# just a stub, no Feature yet\n");
            var validPath = WriteTempFeature(typeof(MarkerForTest).Assembly, "Feature: F\n  Scenario: One\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();

                Assert.IsTrue(suites.Any(s => s.Tests.Count == 0), "the feature-less file's suite has no tests");
                var validSuite = suites.Single(s => s.Name == "F");
                Assert.AreEqual(1, validSuite.Tests.Count);
            }
            finally
            {
                DeleteTempFeature(featureLessPath);
                DeleteTempFeature(validPath);
            }
        }

        [Test]
        public void BuildFrom_DisambiguatesTwoScenariosWithTheSameTitle_InOneFeature()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  Scenario: Same\n    Given step one\n  Scenario: Same\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var names = suites.Single(s => s.Name == "F").Tests.Select(t => t.Name).ToList();
                Assert.AreEqual(2, names.Distinct().Count());
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AddsEachTagAsAnNUnitCategory()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  @smoke\n  Scenario: One\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = suites.Single(s => s.Name == "F").Tests.Single();
                CollectionAssert.Contains(test.Properties["Category"], "smoke");
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_GeneratedTestMethod_ReflectsAsReturningIEnumerator()
        {
            // This is the fact Unity's own WorkItemFactory keys off of to decide whether
            // to pump a test across frames at all — see com.unity.test-framework's
            // WorkItemFactory.Create, which checks testMethod.Method.ReturnType.Type,
            // never any attribute. If this slips, every generated scenario test would
            // run its body zero times and silently "pass".
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly, "Feature: F\n  Scenario: One\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "F").Tests.Single();
                Assert.AreEqual(typeof(IEnumerator), test.Method.ReturnType.Type);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AddsFeatureTagsToEveryScenarioAsCategories()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "@slow\nFeature: F\n  @smoke\n  Scenario: One\n    Given step one\n  Scenario: Two\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var tests = suites.Single(s => s.Name == "F").Tests;
                CollectionAssert.AreEquivalent(new[] { "slow", "smoke" }, tests[0].Properties["Category"]);
                CollectionAssert.AreEquivalent(new[] { "slow" }, tests[1].Properties["Category"]);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_PickleTagFilterExcludesANonMatchingScenario_FromTheGeneratedSuite()
        {
            PickleTagFilter.Expression = "@smoke";
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  @smoke\n  Scenario: Keep\n    Given step one\n  Scenario: Drop\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var names = suites.Single(s => s.Name == "F").Tests.Select(t => t.Name).ToList();
                Assert.AreEqual(new[] { "Keep" }, names);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_PickleTagFilter_LeavesScenarioTestNames_MatchingOnlyTheBuiltScenarios()
        {
            PickleTagFilter.Expression = "@smoke";
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  @smoke\n  Scenario: Keep\n    Given step one\n  Scenario: Drop\n    Given step one\n");
            try
            {
                new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var run = PickleFeatureRun.FeatureSuitesByFullName.Values.Single(r => r.FeatureName == "F");
                Assert.AreEqual(1, run.ScenarioTestNames.Count);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_GeneratedTestMethod_IsRunnable_WithNoLeftoverExpectedResult()
        {
            // NUnit's builder marks a non-void test NotRunnable unless an expected result is declared during the
            // build; the flag must then be cleared so the returned IEnumerator is never compared against it.
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly, "Feature: F\n  Scenario: One\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "F").Tests.Single();
                Assert.AreEqual(RunState.Runnable, test.RunState, (string)test.Properties.Get(PropertyNames.SkipReason));
                Assert.IsFalse(test.parms.HasExpectedResult);
                Assert.AreEqual("One", test.Name);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_GeneratedTestMethod_RunsTheScenarioSteps_WhenInvokedTheWayUnityInvokesIt()
        {
            // Same call Unity's TestEnumeratorWrapper makes: Method.MethodInfo.Invoke(fixture, parms.OriginalArguments).
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  Scenario: One\n    Given step one\n    When step two waits a frame\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "F").Tests.Single();
                RecordingSteps.Calls.Clear();

                var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
                var frames = 0;
                while (enumerator.MoveNext()) frames++;

                Assert.AreEqual(new[] { "one", "two-start", "two-end" }, RecordingSteps.Calls);
                Assert.Greater(frames, 0);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_ParseErrorPlaceholder_FailsWithTheParserMessage_WhenInvoked()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly, "not: valid gherkin {{{");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var suite = suites.Single(s => s.Name == Path.GetFileNameWithoutExtension(featurePath));
                var test = (TestMethod)suite.Tests.Single();
                Assert.AreEqual(RunState.Runnable, test.RunState);

                var thrown = Assert.Throws<TargetInvocationException>(
                    () => test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments));
                Assert.IsInstanceOf<AssertionException>(thrown.InnerException);
                StringAssert.Contains(featurePath, thrown.InnerException.Message);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_EventuallyStep_IsReachable_AndRetriesInnerStepsAgainstTheScenariosOwnSharedContext()
        {
            // Critical #2 regression, through the real pipeline: the built-in Eventually step lives in Pickle's own
            // assembly (must be scanned), its inner steps must resolve the SAME scenario-scoped context the other
            // step classes got (not a fresh container), and an IEnumerator inner step's body must actually run.
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: Eventually pipeline\n" +
                "  Scenario: Shared context\n" +
                "    Given the eventually-fixture context is primed\n" +
                "    Then eventually the eventually-fixture context reads primed within 1 seconds\n" +
                "    Then eventually the eventually-fixture coroutine check passes on attempt 3 within 5 seconds\n" +
                "    Then the eventually-fixture coroutine check ran 3 times\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "Eventually pipeline").Tests.Single();
                EventuallyFixtureContext.Instances.Clear();

                var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
                while (enumerator.MoveNext()) { }

                Assert.AreEqual(1, EventuallyFixtureContext.Instances.Count,
                    "every step class in the scenario, including ones resolved by Eventually, must share one context");
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AnOutlineWithAnUnmatchedPlaceholder_BuildsANormalTest_ThatFailsAsAnUndefinedStepWhenInvoked()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: Broken outline\n" +
                "  Scenario Outline: Bad column\n    Given step <missing>\n    Examples:\n      | v |\n      | 1 |\n" +
                "  Scenario: Fine in the same file\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var suite = suites.Single(s => s.Name == "Broken outline");

                Assert.AreEqual(2, suite.Tests.Count);
                Assert.IsTrue(suite.Tests.Any(t => t.Name == "Fine in the same file"));
                var outlineTest = (TestMethod)suite.Tests.Single(t => t.Name == "Bad column (v: 1)");

                var enumerator = (IEnumerator)outlineTest.Method.MethodInfo.Invoke(null, outlineTest.parms.OriginalArguments);
                var thrown = Assert.Throws<PickleMissingStepException>(() => { while (enumerator.MoveNext()) { } });
                StringAssert.Contains("missing", thrown.Message);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AnOutlineWithABackgroundPlaceholder_LeavesItLiteral_AndFailsAsAnUndefinedStepWhenInvoked()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: Broken background placeholder\n  Background:\n    Given step <nope>\n" +
                "  Scenario Outline: Outline\n    Given step one\n    Examples:\n      | v |\n      | 1 |\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "Broken background placeholder").Tests.Single();

                var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
                var thrown = Assert.Throws<PickleMissingStepException>(() => { while (enumerator.MoveNext()) { } });
                StringAssert.Contains("nope", thrown.Message);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AnOutlineInsideARule_LeavesARuleLevelBackgroundPlaceholder_Literal()
        {
            // "v" is a real Examples column, and its row value ("one") resolves to a step that IS defined
            // (ScenarioRunnerTests.One, "^step one$", scanned in this same test assembly) - so this only fails as
            // expected when the Rule-level Background step is left literal. If it were substituted (the bug this
            // fix removes), "step <v>" would become "step one", which matches a real binding and throws nothing,
            // making Assert.Throws itself fail - a real RED, not a placeholder that was always going to be undefined.
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: Broken rule background placeholder\n" +
                "  Rule: R\n" +
                "    Background:\n      Given step <v>\n" +
                "    Scenario Outline: Outline\n      Given step one\n      Examples:\n        | v   |\n        | one |\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "Broken rule background placeholder").Tests.Single();

                var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
                var thrown = Assert.Throws<PickleMissingStepException>(() => { while (enumerator.MoveNext()) { } });
                StringAssert.Contains("<v>", thrown.Message);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_BuildsEveryExamplesBlock_AndAppliesABlocksTagsOnlyToItsOwnRows()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: Two examples blocks\n" +
                "  Scenario Outline: O\n    Given step one\n" +
                "    Examples: first\n      | v |\n      | 1 |\n      | 2 |\n" +
                "    @second\n    Examples: second\n      | v |\n      | 3 |\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var tests = suites.Single(s => s.Name == "Two examples blocks").Tests;
                Assert.AreEqual(new[] { "O (v: 1)", "O (v: 2)", "O (v: 3)" }, tests.Select(t => t.Name).ToArray());
                CollectionAssert.DoesNotContain(tests[0].Properties["Category"], "second");
                CollectionAssert.Contains(tests[2].Properties["Category"], "second");
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_BuildsScenariosNestedInARule()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: With a rule\n  Scenario: Top\n    Given step one\n" +
                "  @ruled\n  Rule: R\n    Scenario: Inside\n      Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var tests = suites.Single(s => s.Name == "With a rule").Tests;
                Assert.AreEqual(new[] { "Top", "Inside" }, tests.Select(t => t.Name).ToArray());
                CollectionAssert.Contains(tests[1].Properties["Category"], "ruled");
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFrom_AStepUsingACustomParameterType_CompilesAndRunsWithTheRegisteredConverter()
        {
            ColorParameterTypeSteps.Captured = null;
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  Scenario: One\n    Given the light turns red\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var test = (TestMethod)suites.Single(s => s.Name == "F").Tests.Single();

                var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
                while (enumerator.MoveNext()) { }

                Assert.AreEqual(Color.Red, ColorParameterTypeSteps.Captured);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFeatureSuite_RecordsEveryScenarioTest_IntoScenarioTestNames()
        {
            // There is no more "placeholder" test distinct from a real scenario test (an unmatched outline
            // placeholder now builds a normal test that fails as an undefined step when invoked, per
            // BuildFrom_AnOutlineWithAnUnmatchedPlaceholder_BuildsANormalTest_ThatFailsAsAnUndefinedStepWhenInvoked
            // above) - so every built scenario test, including that one, is recorded as scheduled.
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: F\n  Scenario: Fine\n    Given step one\n" +
                "  Scenario Outline: Bad\n    Given step <missing>\n    Examples:\n      | v |\n      | 1 |\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var suite = suites.Single(s => s.Name == "F");
                var run = PickleFeatureRun.FeatureSuitesByFullName[suite.FullName];

                Assert.AreEqual(2, suite.Tests.Count);
                Assert.AreEqual(2, run.ScenarioTestNames.Count);
                CollectionAssert.Contains(run.ScenarioTestNames, suite.Tests.Single(t => t.Name == "Fine").FullName);
                CollectionAssert.Contains(run.ScenarioTestNames, suite.Tests.Single(t => t.Name == "Bad (v: 1)").FullName);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFeatureSuite_SetsFeatureTags_FromTheFeaturesOwnTags_NotAnyScenariosTags()
        {
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "@slow\nFeature: F\n  @smoke\n  Scenario: One\n    Given step one\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var suite = suites.Single(s => s.Name == "F");
                var run = PickleFeatureRun.FeatureSuitesByFullName[suite.FullName];

                Assert.AreEqual(new[] { "slow" }, run.FeatureTags);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        [Test]
        public void BuildFeatureSuite_RunsBeforeFeatureOnce_SharesOneFeatureContainerInstance_AndRunsAfterFeatureOnce_AcrossThreeScenarios()
        {
            EndToEndFeatureHooks.Calls.Clear();
            var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
                "Feature: Shared scene\n" +
                "  Scenario: One\n    Given the scene is loaded\n" +
                "  Scenario: Two\n    Given the scene is loaded\n" +
                "  Scenario: Three\n    Given the scene is loaded\n");
            try
            {
                var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
                var suite = suites.Single(s => s.Name == "Shared scene");
                var run = PickleFeatureRun.FeatureSuitesByFullName[suite.FullName];
                run.SetScheduledCount(suite.Tests.Count); // simulates what PrettyReportCallbacks.RunStarted does on a real run

                foreach (var test in suite.Tests.Cast<TestMethod>())
                {
                    var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
                    while (enumerator.MoveNext()) { }
                }

                Assert.AreEqual(new[]
                {
                    "before-feature",
                    "saw-load-count:1",
                    "saw-load-count:1",
                    "saw-load-count:1",
                    "after-feature",
                }, EndToEndFeatureHooks.Calls);
            }
            finally { DeleteTempFeature(featurePath); }
        }

        static string WriteTempFeature(Assembly assembly, string content)
        {
            var asmdefPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.GetName().Name);
            var folder = Path.GetFullPath(Path.GetDirectoryName(asmdefPath));
            var path = Path.Combine(folder, Guid.NewGuid() + ".feature");
            File.WriteAllText(path, content);
            return path;
        }

        static void DeleteTempFeature(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
