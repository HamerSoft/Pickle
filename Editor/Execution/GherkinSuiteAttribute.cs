using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution.BuiltInSteps;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Builders;
#if UNITY_7000_0_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Put this on exactly one empty marker class per test assembly. NUnit hands the marker to
    /// <see cref="BuildFrom"/>, which fans it out into one <see cref="TestSuite"/> per <c>.feature</c> file found
    /// under that assembly's folder, each holding one test per scenario (one per Examples row for an outline).
    /// </summary>
    /// <remarks>
    /// Every generated scenario test wraps the real, <see cref="IEnumerator"/>-returning
    /// <see cref="PickleScenarioTestMethods.RunPickleScenario"/> method and is built through NUnit's own
    /// <see cref="NUnitTestCaseBuilder"/>, the same way Unity's <c>UnityTestAttribute</c> builds a
    /// <c>[UnityTest]</c>. Unity's <c>WorkItemFactory</c> decides whether to pump a test across frames by looking
    /// at the reflected return type of the test's method, so this has to be a genuine method, not a synthetic one.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class GherkinSuiteAttribute : Attribute, IFixtureBuilder
    {
        private const string PARSE_ERROR_TEST_NAME = "Feature file could not be parsed";
        private const string OUTLINE_ERROR_SUFFIX = " (invalid Scenario Outline)";

        private static readonly MethodInfo RunScenarioMethod =
            typeof(PickleScenarioTestMethods).GetMethod(nameof(PickleScenarioTestMethods.RunPickleScenario));

        private static readonly MethodInfo FailParseMethod =
            typeof(PickleScenarioTestMethods).GetMethod(nameof(PickleScenarioTestMethods.FailWithParseError));

        readonly NUnitTestCaseBuilder _builder = new NUnitTestCaseBuilder();

        public IEnumerable<TestSuite> BuildFrom(ITypeInfo typeInfo)
        {
            var suites = new List<TestSuite>();
            var usedSuiteNames = new HashSet<string>();

            foreach (var path in FeatureFileLocator.FindFeatureFiles(typeInfo.Assembly))
            {
                PickleFeature feature;
                try
                {
                    feature = GherkinDocumentLoader.Load(path);
                }
                catch (PickleParseException e)
                {
                    var name = UniqueName(Path.GetFileNameWithoutExtension(path), usedSuiteNames);
                    suites.Add(BuildParseErrorSuite(typeInfo, name, e.Message));
                    continue;
                }

                var suiteName = UniqueName(FeatureDisplayName(feature, path), usedSuiteNames);
                suites.Add(BuildFeatureSuite(typeInfo, suiteName, feature));
            }

            return suites;
        }

        private TestSuite BuildFeatureSuite(ITypeInfo markerType, string suiteName, PickleFeature feature)
        {
            var suite = CreateSuite(markerType, suiteName);
            var featureTags = feature.Tags.Select(ScenarioStepListBuilder.StripTagPrefix).Distinct().ToList();
            var run = new PickleFeatureRun(suite.Name, markerType.Assembly, featureTags);
            PickleFeatureRun.FeatureSuitesByFullName[suite.FullName] = run;
            var usedTestNames = new HashSet<string>();

            foreach (var scenario in feature.Scenarios)
            {
                // Feature tags apply to every scenario in the file, alongside the scenario's own.
                var tags = feature.Tags.Concat(scenario.Tags).Select(ScenarioStepListBuilder.StripTagPrefix).Distinct().ToList();

                IReadOnlyList<PickleScenarioCase> cases;
                try
                {
                    cases = ScenarioStepListBuilder.Build(feature, scenario);
                }
                catch (PickleOutlinePlaceholderException e)
                {
                    // One malformed outline (or a Background step with a stray <placeholder>) becomes one failing
                    // test for that scenario; it must not escape BuildFrom and take every feature in the assembly
                    // down with it.
                    var errorName = UniqueName(scenario.Name + OUTLINE_ERROR_SUFFIX, usedTestNames);
                    var message = $"Scenario Outline \"{scenario.Name}\" in feature \"{suiteName}\" could not be expanded: {e.Message}";
                    var errorTest = BuildFailingTest(markerType, suite, errorName, message);
                    foreach (var tag in tags)
                        errorTest.Properties.Add(PropertyNames.Category, tag);
                    suite.Add(errorTest);
                    continue;
                }

                foreach (var scenarioCase in cases)
                {
                    var testName = UniqueName(scenarioCase.TestName, usedTestNames);
                    var test = BuildScenarioTest(markerType, suite, testName, run, scenarioCase);
                    run.ScenarioTestNames.Add(test.FullName);
                    // scenarioCase.Tags is already the full feature + scenario + Examples-row tag set, stripped and deduplicated.
                    foreach (var tag in scenarioCase.Tags)
                        test.Properties.Add(PropertyNames.Category, tag);
                    suite.Add(test);
                }
            }

            return suite;
        }

        private TestMethod BuildScenarioTest(ITypeInfo markerType, TestSuite suite, string testName, PickleFeatureRun run,
            PickleScenarioCase scenarioCase)
        {
            // Mirrors UnityTestAttribute.CreateTestMethod + AdaptToUnityTestMethod: NUnit marks a non-void method
            // NotRunnable unless an expected result is declared, so declare one for the build and clear the flag
            // afterwards so the IEnumerator is never compared against it.
            var parms = new TestCaseParameters(new object[] { run, scenarioCase })
            {
                ExpectedResult = new object(),
                HasExpectedResult = true
            };

            var test = _builder.BuildTestMethod(WrapMethod(markerType, RunScenarioMethod), suite, parms);
            if (test.parms != null)
                test.parms.HasExpectedResult = false;

            Rename(test, suite, testName);
            return test;
        }

        private TestSuite BuildParseErrorSuite(ITypeInfo markerType, string suiteName, string message)
        {
            var suite = CreateSuite(markerType, suiteName);
            suite.Add(BuildFailingTest(markerType, suite, PARSE_ERROR_TEST_NAME, message));
            return suite;
        }

        /// <summary>A runnable test that always fails with <paramref name="message"/>: the stand-in for input Pickle could not build.</summary>
        private TestMethod BuildFailingTest(ITypeInfo markerType, TestSuite suite, string testName, string message)
        {
            var parms = new TestCaseParameters(new object[] { message });
            var test = _builder.BuildTestMethod(WrapMethod(markerType, FailParseMethod), suite, parms);
            Rename(test, suite, testName);
            return test;
        }

        private static TestSuite CreateSuite(ITypeInfo markerType, string suiteName)
        {
            // The suite carries the marker's type info so Unity attributes the tests to the user's test assembly
            // (assembly-name filters, test ids). NUnit constructs the marker as the fixture object; the backing
            // methods are static, so they never need it.
            return new TestFixture(markerType)
            {
                Name = suiteName,
                FullName = markerType.FullName + "." + suiteName
            };
        }

        private static IMethodInfo WrapMethod(ITypeInfo markerType, MethodInfo method)
        {
            // MethodWrapper keeps the reported TypeInfo (the marker) separate from the real MethodInfo that gets
            // invoked, so Method.ReturnType reflects the real method's return type.
            return new MethodWrapper(markerType.Type, method);
        }

        private static void Rename(Test test, Test suite, string name)
        {
            // Set after the build rather than through parms.TestName: NUnit treats a name containing '{' as a
            // name-format pattern, which would mangle scenario titles that contain braces.
            test.Name = name;
            test.FullName = suite.FullName + "." + name;
        }

        private static string FeatureDisplayName(PickleFeature feature, string path)
        {
            return string.IsNullOrWhiteSpace(feature.Name) ? Path.GetFileNameWithoutExtension(path) : feature.Name;
        }

        private static string UniqueName(string name, ISet<string> usedNames)
        {
            var candidate = name;
            for (var n = 2; usedNames.Contains(candidate); n++)
                candidate = name + " #" + n;
            usedNames.Add(candidate);
            return candidate;
        }
    }

    /// <summary>
    /// Everything one feature file's scenario tests share: its name for reporting, and the step/hook registries
    /// for the test assembly. The registries are built lazily on the first scenario run (so building the test tree
    /// stays cheap) and then cached per assembly for the lifetime of the domain - every feature file of an assembly
    /// shares one scan. On Mono, Unity rebuilds the whole domain on every recompile, which is the natural
    /// invalidation point. Under CoreCLR a recompile no longer does that, so <see cref="ClearCacheOnCodeReload"/>
    /// stands in for it there.
    /// </summary>
    // partial: required by [ClearCacheBetweenCodeLoads]'s code generator (Unity analyzer UAC0031), even though
    // this class has no other part - harmless on Mono, where the attribute doesn't exist at all.
    public sealed partial class PickleFeatureRun
    {
        static readonly object CacheLock = new object();
        static readonly Dictionary<Assembly, StepAndHookRegistries> Cache = new Dictionary<Assembly, StepAndHookRegistries>();

        internal static readonly Dictionary<string, PickleFeatureRun> FeatureSuitesByFullName = new Dictionary<string, PickleFeatureRun>();

#if UNITY_7000_0_OR_NEWER
        [ClearCacheBetweenCodeLoads]
        static void ClearCacheOnCodeReload()
        {
            lock (CacheLock)
            {
                Cache.Clear();
                FeatureSuitesByFullName.Clear();
            }
        }
#endif

        readonly Assembly _stepAssembly;
        StepAndHookRegistries _registries;
        FeatureContainer _featureContainer;

        public string FeatureName { get; }

        public IReadOnlyList<string> FeatureTags { get; }

        internal readonly HashSet<string> ScenarioTestNames = new HashSet<string>();

        public PickleFeatureRun(string featureName, Assembly stepAssembly, IReadOnlyList<string> featureTags = null)
        {
            FeatureName = featureName;
            _stepAssembly = stepAssembly;
            FeatureTags = featureTags ?? Array.Empty<string>();
        }

        public StepRegistry Registry => Registries.Steps;

        public HookRegistry Hooks => Registries.Hooks;

        public FeatureContainer FeatureContainer => _featureContainer ??= new FeatureContainer();

        public int? ScheduledCount { get; private set; }
        int _started;
        int _finished;

        internal void SetScheduledCount(int count)
        {
            ScheduledCount = count;
            _started = 0;
            _finished = 0;
        }

        /// <summary>Returns true the first time this is called since the last <see cref="SetScheduledCount"/> (or ever, if it was never called).</summary>
        internal bool MarkScenarioStarted()
        {
            _started++;
            if (ScheduledCount == null)
            {
                // No real ScheduledCount was ever set (a direct ScenarioRunner.Run caller bypassing
                // GherkinSuiteAttribute/PrettyReportCallbacks entirely - every unit test that doesn't call
                // SetScheduledCount): every call here is its own independent "first", so the lazily-built
                // FeatureContainer must not survive from one such "first" to the next, or a BeforeFeature hook's
                // registrations would leak from one scenario into the next scenario's supposedly-fresh "first".
                // Reset happens here (before BeforeFeature itself runs and might access FeatureContainer), not on
                // every call unconditionally - when a real ScheduledCount is set there is only ever one genuine
                // "first", and resetting there would wipe out that feature's own registrations before AfterFeature
                // or the rest of its scenarios ever see them.
                _featureContainer = null;
                return true;
            }

            return _started == 1;
        }

        /// <summary>Returns true once <see cref="ScheduledCount"/> scenarios have finished (or on every call, if it was never set).</summary>
        internal bool MarkScenarioFinished()
        {
            _finished++;
            return ScheduledCount == null || _finished >= ScheduledCount.Value;
        }

        /// <summary>
        /// Builds a fresh <see cref="ScenarioContainer"/> parented on this feature's <see cref="FeatureContainer"/>
        /// and pre-registered with this feature's <see cref="StepRegistry"/> and a fresh <see cref="UnityStepClock"/> -
        /// the baseline registrations every scenario (whether run normally or forced by the <c>AfterFeature</c>
        /// backstop) needs available to resolve. The one shared place both <see cref="PickleScenarioTestMethods.RunPickleScenario"/>
        /// and <see cref="ScenarioRunner"/>'s run-end backstop build their container from, so the two can't drift apart.
        /// </summary>
        internal ScenarioContainer BuildScenarioContainer()
        {
            var container = new ScenarioContainer(FeatureContainer);
            container.Register(Registry);
            container.Register<IStepClock>(new UnityStepClock());
            return container;
        }

        StepAndHookRegistries Registries
        {
            get
            {
                if (_registries == null)
                    _registries = For(_stepAssembly);
                return _registries;
            }
        }

        /// <summary>
        /// The assemblies whose step definitions and hooks a test assembly's scenarios can use: the test assembly
        /// itself, plus Pickle's own assembly for the built-in steps (e.g. Eventually).
        /// </summary>
        internal static IReadOnlyList<Assembly> StepAssembliesFor(Assembly testAssembly)
        {
            var builtIns = typeof(EventuallySteps).Assembly;
            return testAssembly == builtIns ? new[] { testAssembly } : new[] { testAssembly, builtIns };
        }

        static StepAndHookRegistries For(Assembly testAssembly)
        {
            lock (CacheLock)
            {
                if (Cache.TryGetValue(testAssembly, out var cached))
                    return cached;

                var parameterTypes = new ParameterTypeRegistry();
                var registry = new StepRegistry();
                var hooks = new HookRegistry();
                var assemblies = StepAssembliesFor(testAssembly);

                // Parameter types must be scanned across EVERY assembly before any step/hook scanning below:
                // [Given]/[When]/[Then] patterns compile lazily, the first time they're read, and a pattern in
                // one assembly may reference a custom {parameterType} defined via [ParameterType] in another -
                // interleaving the two scans per-assembly would only guarantee the ordering within one
                // assembly's own iteration, not across the whole set.
                foreach (var assembly in assemblies)
                {
                    parameterTypes.ScanAssembly(assembly, IsNotIgnored);
                }

                // A malformed/conflicting [ParameterType] definition is recorded, not thrown (one bad definition
                // must not abort the whole assembly's scan) - log it loudly here so it's visible instead of
                // silently discarded. See ADR 0015.
                foreach (var invalid in parameterTypes.InvalidDefinitions)
                {
                    UnityEngine.Debug.LogError($"Pickle: invalid [ParameterType] definition - {invalid}");
                }

                foreach (var assembly in assemblies)
                {
                    registry.ScanAssembly(assembly, IsNotIgnored);
                    hooks.ScanAssembly(assembly, IsNotIgnored);
                }

                var built = new StepAndHookRegistries(registry, hooks);
                Cache[testAssembly] = built;
                return built;
            }
        }

        static bool IsNotIgnored(Type type) => !type.IsDefined(typeof(PickleIgnoreAttribute), inherit: false);

        sealed class StepAndHookRegistries
        {
            public readonly StepRegistry Steps;
            public readonly HookRegistry Hooks;

            public StepAndHookRegistries(StepRegistry steps, HookRegistry hooks)
            {
                Steps = steps;
                Hooks = hooks;
            }
        }

        public override string ToString() => FeatureName;
    }

    /// <summary>
    /// The real methods the generated NUnit tests wrap. They are public because NUnit refuses to run a
    /// non-public test method, and static because NUnit invokes them against the user's marker instance, not
    /// an instance of this class.
    /// </summary>
    public static class PickleScenarioTestMethods
    {
        /// <summary>Runs one scenario case with a fresh, scenario-scoped <see cref="ScenarioContainer"/>.</summary>
        public static IEnumerator RunPickleScenario(PickleFeatureRun feature, PickleScenarioCase scenarioCase)
        {
            var registry = feature.Registry;
            var container = feature.BuildScenarioContainer();
            return ScenarioRunner.Run(scenarioCase, feature.FeatureName, registry, container, feature.Hooks, feature);
        }

        /// <summary>Stands in for input Pickle could not turn into runnable scenarios (a feature file that failed to parse, an outline that could not be expanded).</summary>
        public static void FailWithParseError(string message)
        {
            Assert.Fail(message);
        }
    }
}
