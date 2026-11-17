# How Pickle's tests get discovered and run

This walks through what actually happens between writing a `.feature` file and seeing a result
in Unity's Test Runner window - from test-tree construction through to a single step executing.

## 1. Discovery happens at test-tree build time, not at "Run" time

Whenever Unity reloads the domain (a recompile) or the Test Runner window is opened/refreshed,
NUnit walks every test assembly looking for `[TestFixture]`-shaped classes. `GherkinSuiteAttribute`
(`Editor/Execution/GherkinSuiteAttribute.cs`) implements NUnit's `IFixtureBuilder` interface - that
is the extension point. When NUnit's fixture builder hits a class marked `[GherkinSuite]` (e.g. the
Sphere Demo sample's `SphereDemoGherkinSuite`), it does not look at that class's own methods at all;
instead it calls `GherkinSuiteAttribute.BuildFrom(ITypeInfo)` and uses whatever `TestSuite`s that
returns. This is the same extension point Unity's own built-in test-generation attributes use -
Pickle just plugs into it.

## 2. `BuildFrom` turns `.feature` files into real NUnit test objects, right then

Inside `BuildFrom`:

- `FeatureFileLocator.FindFeatureFiles(typeInfo.Assembly)` finds every `.feature` file under that
  marker class's `.asmdef` folder (recursing, but stopping at any nested `.asmdef`/`.asmref`).
- Each file is parsed via the vendored Gherkin parser (`GherkinDocumentLoader`) into Pickle's
  document model.
- `ScenarioStepListBuilder` expands each `PickleScenario` into one or more concrete
  `PickleScenarioCase`s (one for a plain scenario, one per Examples row for an outline).
- For each case, `NUnitTestCaseBuilder.BuildTestMethod` - NUnit's own machinery, the same thing
  Unity's `[UnityTest]` uses internally - builds a real `TestMethod`, wrapping one shared, genuinely
  reflected method: `PickleScenarioTestMethods.RunPickleScenario(PickleFeatureRun, PickleScenarioCase)`,
  with that specific case baked in as its parameters.

So by the time a scenario name shows up in the Test Runner tree, that is already a concrete
`TestMethod` object sitting in memory, closed over its own `PickleScenarioCase` - built the moment
the domain reloaded, before anyone clicks Run. Editing a `.feature` file and recompiling is what
makes scenarios appear, disappear, or get renamed in that list.

## 3. Why it has to be a real reflected method

`RunPickleScenario` genuinely returns `IEnumerator` - it is not a synthetic wrapper. That matters
because Unity's `WorkItemFactory` decides whether to pump a test across frames (a
`[UnityTest]`-style run) purely by inspecting the *actual reflected return type* of the backing
method, never an attribute. If Pickle faked this with some proxy method, Unity would run it as a
plain, instant `[Test]` instead of frame-pumping it - silently breaking any scenario whose steps
need more than one frame.

## 4. Clicking "Run" just executes that already-built node

NUnit invokes `RunPickleScenario(feature, scenarioCase)`. That method:

- Builds a fresh `ScenarioContainer` (one per scenario - this is the DI scope)
- Registers `feature.Registry` (the `StepRegistry`) and a `UnityStepClock`
- Calls `ScenarioRunner.Run(scenarioCase, featureName, registry, container, hooks)`

`feature.Registry`/`feature.Hooks` come from `PickleFeatureRun`, which lazily scans the test
assembly (plus Pickle's own built-in assembly, for `Eventually`) for
`[Given]/[When]/[Then]`/`[BeforeScenario]/[AfterScenario]` methods once, then caches that scan for
the lifetime of the domain - every feature file in that assembly shares one scan.

## 5. `ScenarioRunner.Run` is the actual engine

For each step in the case: `StepRegistry.Match(step.Text)` regexes against every registered step's
compiled pattern, `ArgumentExtractor.Extract` converts the regex captures to the step method's real
parameter types, and the method is invoked by reflection (`CoroutineRunner.Invoke`). If it returns
an `IEnumerator`, `CoroutineRunner.Run` drives it (and anything it nests) frame by frame. A thrown
exception propagates back out through the outer `IEnumerator`'s `MoveNext()` - which is exactly what
makes NUnit mark the test red, same as any hand-written test.

## A loose thread worth knowing about

`FeatureFileLocator.ModeForAssembly` computes EditMode-vs-PlayMode for an assembly, but nothing in
production code actually calls it (only its own unit test exercises it). Tests still land correctly
under the EditMode/PlayMode tabs because Unity's Test Runner already segregates test assemblies by
platform restriction before Pickle ever sees them - an assembly restricted to `includePlatforms:
["Editor"]` has EditMode tests, period. Pickle does not need to branch on this itself. This method
is currently dead code.
