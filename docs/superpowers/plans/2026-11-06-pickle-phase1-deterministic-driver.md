# Pickle Phase 1 — Deterministic Gherkin Driver Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let `.feature` files inside a Unity test assembly become real, individually runnable NUnit tests — one per Scenario, one per Examples row — using a global, reusable step vocabulary, on both Mono and CoreCLR.

**Architecture:** The official Gherkin parser turns `.feature` text into a small Pickle-owned document model. A reflection-based registry discovers `[Given]`/`[When]`/`[Then]` methods anywhere in a test assembly. One Pickle-provided marker attribute per test assembly (`[GherkinSuite]`) hooks NUnit's `IFixtureBuilder` extensibility to fan out every discovered `.feature` file into a `TestSuite`, with no code ever generated to disk. Each generated test resolves a fresh, scenario-scoped DI container, matches and runs its steps in order (pumping `IEnumerator` steps across frames), and records a plain result model that a separate reporter formats into a text file.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), vendored official Cucumber Gherkin parser and Cucumber Expressions parser (compiled DLLs under `Plugins/`).

**Spec:** `docs/superpowers/specs/2026-11-05-pickle-phase1-design.md`

## Global Constraints

- Unity minimum version 2021.3.
- No `async Task`/UniTask step signatures — steps return `void` or `IEnumerator` only.
- No C# 9+ `record` types — use plain classes or `readonly struct`s.
- `.feature` files live only inside a test assembly's folder tree (`Tests/EditMode/...` or `Tests/PlayMode/...`), never a runtime assembly.
- No per-feature stub class — exactly one `[GherkinSuite]` marker class per test assembly, written once.
- An ambiguous step match is a loud, named failure — never a silent pick.
- No codegen to disk — tests are built dynamically via `IFixtureBuilder`.
- Reuse the already-declared `com.unity.nuget.newtonsoft-json` / `com.unity.nuget.mono-cecil` dependencies rather than adding redundant ones; neither is required for Phase 1's own logic.
- Vendor the official Gherkin parser and the official Cucumber Expressions parser as compiled DLLs under `Plugins/` — no NuGet tooling required of consumers.

## Review Focus

- A step pattern captures a different number/type of values than its method's parameters — must fail with a clear "argument mismatch" message, not a raw `TargetParameterCountException`. (Task 4)
- Two scenarios — or two Examples rows — produce the same test name — must be disambiguated, never silently collide in the Test Runner tree. (Task 7)
- A `.feature` file has a Gherkin syntax error — must surface as one clearly-failing test naming the file and the parse error, not crash discovery for every other feature in the assembly. (Task 12)
- No step definition anywhere matches a step's text — must throw a clear "no step definition found" message, not a null reference. (Task 3)
- Two constructor-injected context types depend on each other (a cycle) — `ScenarioContainer` must throw a clear error, not stack-overflow. (Task 5)

---

## File Structure

```
com.hamersoft.pickle/
  Editor/
    Parsing/
      PickleDocumentModel.cs        # PickleFeature, PickleScenario, PickleStep, PickleExamples, PickleDataTable
      PickleParseException.cs
      GherkinDocumentLoader.cs
      StepPatternCompiler.cs
    Discovery/
      StepAttribute.cs              # StepAttribute, GivenAttribute, WhenAttribute, ThenAttribute
      StepBinding.cs
      StepRegistry.cs                # + PickleMissingStepException, PickleAmbiguousStepException
      ArgumentExtractor.cs           # + PickleStepArgumentMismatchException
      ScenarioContainer.cs           # + PickleCircularDependencyException
      FeatureFileLocator.cs          # + PickleTestMode
    Execution/
      ScenarioStepListBuilder.cs     # + PickleScenarioCase, PickleOutlinePlaceholderException
      HookRegistry.cs                # + BeforeScenarioAttribute, AfterScenarioAttribute
      ScenarioRunner.cs
      GherkinSuiteAttribute.cs
      BuiltInSteps/
        IStepClock.cs
        UnityStepClock.cs
        EventuallySteps.cs
    Reporting/
      PickleStepResult.cs
      PickleScenarioResult.cs
      ReportAccumulator.cs
      PrettyReportWriter.cs
      PrettyReportCallbacks.cs
    Tooling/
      GherkinSuiteScaffolder.cs      # MenuItem, creates the one-time marker class file
  Plugins/
    Gherkin.dll                      # vendored, from NuGet; .meta is Unity-generated on import
    CucumberExpressions.dll          # vendored, from NuGet; .meta is Unity-generated on import
  Tests/
    Editor/
      Parsing/GherkinDocumentLoaderTests.cs
      Parsing/StepPatternCompilerTests.cs
      Discovery/StepRegistryTests.cs
      Discovery/ArgumentExtractorTests.cs
      Discovery/ScenarioContainerTests.cs
      Discovery/FeatureFileLocatorTests.cs
      Execution/ScenarioStepListBuilderTests.cs
      Execution/HookRegistryTests.cs
      Execution/ScenarioRunnerTests.cs
      Execution/EventuallyStepsTests.cs
      Execution/GherkinSuiteAttributeTests.cs
      Reporting/PrettyReportWriterTests.cs
      Fixtures/*.feature             # tiny sample files used only by the tests above
    PlayMode/                        # new assembly, created in Task 13
      com.hamersoft.pickle.Tests.PlayMode.asmdef
      EndToEnd/
        SampleFeatures/*.feature
        SampleSteps/*.cs
        PickleSmokeTests.cs
```

---

### Task 1: Gherkin parsing — document model and loader

**Files:**
- Create: `Plugins/Gherkin.dll` — vendored from the official Cucumber Gherkin NuGet package; verify exact package id/version at implementation time, pick the netstandard2.0 or netstandard2.1 build. Don't hand-author its `.meta` — Unity generates one on import; open the Inspector afterward and set the plugin's platform compatibility (Editor + Standalone, matching where Pickle's test assemblies run) via the `PluginImporter` settings. Unity requires an Editor restart after changing a DLL's import settings for the change to actually take effect — restart before trusting a compile that depends on it.
- Create: `Editor/Parsing/PickleDocumentModel.cs`
- Create: `Editor/Parsing/PickleParseException.cs`
- Create: `Editor/Parsing/GherkinDocumentLoader.cs`
- Test: `Tests/Editor/Parsing/GherkinDocumentLoaderTests.cs`
- Test fixtures: `Tests/Editor/Fixtures/SimpleFeature.feature`, `Tests/Editor/Fixtures/MalformedFeature.feature`

**Interfaces:**
- Produces:
  - `PickleFeature { string Name; IReadOnlyList<PickleStep> Background; IReadOnlyList<PickleScenario> Scenarios; }`
  - `PickleScenario { string Name; IReadOnlyList<PickleStep> Steps; IReadOnlyList<string> Tags; PickleExamples Examples; }` (`Examples` is `null` for a plain Scenario)
  - `PickleExamples { IReadOnlyList<string> Columns; IReadOnlyList<IReadOnlyDictionary<string,string>> Rows; }`
  - `PickleStep { string Keyword; string Text; PickleDataTable Table; string DocString; }` (`Table`/`DocString` are `null` when absent)
  - `PickleDataTable { IReadOnlyList<IReadOnlyList<string>> Rows; }`
  - `PickleParseException(string filePath, string parserMessage)`
  - `static PickleFeature GherkinDocumentLoader.Load(string absoluteFilePath)`

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Load_ParsesFeatureNameScenariosAndSteps()
{
    var feature = GherkinDocumentLoader.Load(FixturePath("SimpleFeature.feature"));
    Assert.AreEqual("Inventory pickup", feature.Name);
    Assert.AreEqual(1, feature.Scenarios.Count);
    Assert.AreEqual("the player is standing next to a gold coin", feature.Scenarios[0].Steps[0].Text);
}

[Test]
public void Load_ThrowsPickleParseException_OnMalformedFeature()
{
    Assert.Throws<PickleParseException>(() => GherkinDocumentLoader.Load(FixturePath("MalformedFeature.feature")));
}
```

- [ ] **Step 2: Run tests, verify they fail to compile** (types don't exist yet)

- [ ] **Step 3: Implement `PickleDocumentModel.cs`, `PickleParseException.cs`, and `GherkinDocumentLoader.Load`**

Map the vendored parser's own AST (Feature/Background/ScenarioDefinition/Step/Examples/DataTable/DocString nodes) onto the model above. Wrap any exception the vendored parser throws in `PickleParseException`, carrying the file path and the parser's own message so a caller can report exactly which file and why.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Plugins/Gherkin.dll Plugins/Gherkin.dll.meta Editor/Parsing Tests/Editor/Parsing Tests/Editor/Fixtures  # the .meta is Unity-generated, not hand-written
git commit -m "feat: vendor Gherkin parser, add document model and loader"
```

---

### Task 2: Step pattern compilation (Cucumber Expressions + regex)

**Files:**
- Create: `Plugins/CucumberExpressions.dll` — vendored from the official Cucumber Expressions NuGet package. Same note as Task 1: let Unity generate the `.meta`, set platform compatibility via the `PluginImporter` Inspector, and restart the Editor after changing it.
- Create: `Editor/Parsing/StepPatternCompiler.cs`
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`

**Interfaces:**
- Produces: `static Regex StepPatternCompiler.Compile(string pattern)`
  - A pattern starting with `^` is compiled as a raw regex, as-is.
  - Any other pattern is treated as a Cucumber Expression (`{int}`, `{word}`, `{string}`, `{float}`, literal text) and compiled to an equivalent `Regex` via the vendored library.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Compile_RawRegex_WhenPatternStartsWithCaret()
{
    var regex = StepPatternCompiler.Compile(@"^the player has (\d+) gold$");
    Assert.IsTrue(regex.IsMatch("the player has 42 gold"));
}

[Test]
public void Compile_CucumberExpression_WithTypedPlaceholders()
{
    var regex = StepPatternCompiler.Compile("the player has {int} gold");
    var match = regex.Match("the player has 42 gold");
    Assert.IsTrue(match.Success);
    Assert.AreEqual("42", match.Groups[1].Value);
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `StepPatternCompiler.Compile`**

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Plugins/CucumberExpressions.dll Plugins/CucumberExpressions.dll.meta Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs  # the .meta is Unity-generated, not hand-written
git commit -m "feat: compile step patterns from Cucumber Expressions or raw regex"
```

---

### Task 3: Step attributes and the step registry

**Files:**
- Create: `Editor/Discovery/StepAttribute.cs`
- Create: `Editor/Discovery/StepBinding.cs`
- Create: `Editor/Discovery/StepRegistry.cs`
- Test: `Tests/Editor/Discovery/StepRegistryTests.cs`

**Interfaces:**
- Consumes: `StepPatternCompiler.Compile(string)` (Task 2)
- Produces:
  - `abstract class StepAttribute : Attribute { Regex CompiledPattern { get; } }`, with `GivenAttribute`, `WhenAttribute`, `ThenAttribute` subclasses, each `: StepAttribute(string pattern)`
  - `readonly struct StepBinding { Regex Pattern; MethodInfo Method; Type DeclaringType; }`
  - `class StepRegistry { void ScanAssembly(Assembly asm); StepBinding Match(string stepText); }`
  - `class PickleMissingStepException : Exception`
  - `class PickleAmbiguousStepException : Exception`

- [ ] **Step 1: Write the failing tests**

```csharp
class FakeSteps
{
    [Given(@"^the player has (\d+) gold$")]
    public void GivenGold(int amount) { }

    [When(@"^the player jumps$")]
    public void Jump() { }
}

class DuplicateFakeSteps
{
    [Given(@"^the player has (\d+) gold$")]
    public void AlsoGivenGold(int amount) { }
}

[Test]
public void Match_FindsBindingByPattern()
{
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(FakeSteps).Assembly);
    var binding = registry.Match("the player jumps");
    Assert.AreEqual(typeof(FakeSteps), binding.DeclaringType);
}

[Test]
public void Match_ThrowsPickleMissingStepException_WhenNothingMatches()
{
    var registry = new StepRegistry();
    Assert.Throws<PickleMissingStepException>(() => registry.Match("nothing registered for this"));
}

[Test]
public void Match_ThrowsPickleAmbiguousStepException_WhenTwoBindingsMatch()
{
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(FakeSteps).Assembly);
    registry.ScanAssembly(typeof(DuplicateFakeSteps).Assembly);
    Assert.Throws<PickleAmbiguousStepException>(() => registry.Match("the player has 5 gold"));
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `StepAttribute`, `StepBinding`, `StepRegistry`**

`PickleMissingStepException`'s message names the unmatched step text. `PickleAmbiguousStepException`'s message names the step text and every conflicting binding's declaring type + method name.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/StepAttribute.cs Editor/Discovery/StepBinding.cs Editor/Discovery/StepRegistry.cs Tests/Editor/Discovery/StepRegistryTests.cs
git commit -m "feat: add step attributes and a global step registry"
```

---

### Task 4: Argument extraction

**Files:**
- Create: `Editor/Discovery/ArgumentExtractor.cs`
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs`

**Interfaces:**
- Consumes: `StepBinding` (Task 3), `PickleStep`/`PickleDataTable` (Task 1)
- Produces: `static object[] ArgumentExtractor.Extract(StepBinding binding, PickleStep step)`, `class PickleStepArgumentMismatchException : Exception`

- [ ] **Step 1: Write the failing tests**

```csharp
class FakeSteps
{
    public void GivenGold(int amount) { }
    public void GivenTable(string name, PickleDataTable table) { }
    public void GivenOneArg(int a) { }
}

[Test]
public void Extract_ConvertsCapturedGroupToParameterType()
{
    var binding = MakeBinding(@"the player has (\d+) gold", nameof(FakeSteps.GivenGold));
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has 7 gold", null, null));
    Assert.AreEqual(7, args[0]);
}

[Test]
public void Extract_AppendsDataTable_WhenStepHasOneAndMethodExpectsOne()
{
    var binding = MakeBinding(@"a shop named (.*)", nameof(FakeSteps.GivenTable));
    var table = new PickleDataTable(new[] { new[] { "item", "price" } });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a shop named Bob's", table, null));
    Assert.AreSame(table, args[1]);
}

[Test]
public void Extract_ThrowsPickleStepArgumentMismatchException_OnCountMismatch()
{
    var binding = MakeBinding(@"the player has (\d+) gold and (\d+) silver", nameof(FakeSteps.GivenOneArg));
    Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has 1 gold and 2 silver", null, null)));
}
```

`PickleStep`/`PickleDataTable` (Task 1) have no parameterless constructor or public setters — use their real constructors: `PickleStep(string keyword, string text, PickleDataTable table, string docString)`, `PickleDataTable(IReadOnlyList<IReadOnlyList<string>> rows)`. `MakeBinding(pattern, methodName)` is a test-local helper you write: build it with `new StepBinding(new Regex(pattern), typeof(FakeSteps).GetMethod(methodName))` — construct the `Regex` directly rather than via `StepPatternCompiler.Compile`, since these patterns (bare capture groups, no `^` anchor) are raw regex, not Cucumber Expressions, and `StepBinding`'s real constructor is `StepBinding(Regex pattern, MethodInfo method)` (`DeclaringType` is derived from `method.DeclaringType`, not a separate constructor argument).

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `ArgumentExtractor.Extract`**

Convert each regex capture group to the corresponding parameter's type via `Convert.ChangeType`. If the method declares one extra trailing parameter of type `PickleDataTable` or `string` and the step carries a `Table`/`DocString` respectively, append it. Throw `PickleStepArgumentMismatchException` (naming the step text, the expected parameter count/types, and what was actually captured) on any count or conversion mismatch.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ArgumentExtractor.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "feat: extract typed step arguments from pattern captures and tables"
```

---

### Task 5: Scenario-scoped DI container

**Files:**
- Create: `Editor/Discovery/ScenarioContainer.cs`
- Test: `Tests/Editor/Discovery/ScenarioContainerTests.cs`

**Interfaces:**
- Produces:
  - `class ScenarioContainer { void Register<T>(T instance); object Resolve(Type type); }`
  - `class PickleCircularDependencyException : Exception`

- [ ] **Step 1: Write the failing tests**

```csharp
class PlayerContext { }
class InventorySteps { public PlayerContext Player; public InventorySteps(PlayerContext p) => Player = p; }
class CycleA { public CycleA(CycleB b) { } }
class CycleB { public CycleB(CycleA a) { } }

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
public void Resolve_ThrowsPickleCircularDependencyException_OnACycle()
{
    var container = new ScenarioContainer();
    Assert.Throws<PickleCircularDependencyException>(() => container.Resolve(typeof(CycleA)));
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `ScenarioContainer`**

Resolve recursively by walking each constructor's parameter types, tracking the chain of types currently being resolved on the call stack; if a type being resolved is already in that chain, throw `PickleCircularDependencyException` naming the full cycle.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ScenarioContainer.cs Tests/Editor/Discovery/ScenarioContainerTests.cs
git commit -m "feat: add scenario-scoped constructor-injection container"
```

---

### Task 6: Feature file discovery and mode derivation

**Files:**
- Create: `Editor/Discovery/FeatureFileLocator.cs`
- Test: `Tests/Editor/Discovery/FeatureFileLocatorTests.cs`

**Interfaces:**
- Produces:
  - `enum PickleTestMode { EditMode, PlayMode }`
  - `static PickleTestMode FeatureFileLocator.ModeForAssembly(Assembly assembly)`
  - `static IReadOnlyList<string> FeatureFileLocator.FindFeatureFiles(Assembly assembly)`

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void ModeForAssembly_ReturnsEditMode_ForEditorOnlyAssembly()
{
    // this test assembly itself is Editor-only
    var mode = FeatureFileLocator.ModeForAssembly(typeof(FeatureFileLocatorTests).Assembly);
    Assert.AreEqual(PickleTestMode.EditMode, mode);
}

[Test]
public void FindFeatureFiles_ReturnsFeatureFilesUnderTheAssemblyFolder()
{
    var tempFeaturePath = CreateTempFeatureFileUnder(typeof(FeatureFileLocatorTests).Assembly);
    try
    {
        var found = FeatureFileLocator.FindFeatureFiles(typeof(FeatureFileLocatorTests).Assembly);
        Assert.Contains(tempFeaturePath, found);
    }
    finally { DeleteTempFeatureFile(tempFeaturePath); }
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `FeatureFileLocator`**

`ModeForAssembly` looks up the assembly in `CompilationPipeline.GetAssemblies()` and checks whether its platform restriction is Editor-only. `FindFeatureFiles` uses `AssetDatabase.FindAssets("glob:\"*.feature\"", new[] { assemblyFolder })` (or an equivalent folder-scoped search) where `assemblyFolder` is the directory containing the assembly's `.asmdef`.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/FeatureFileLocator.cs Tests/Editor/Discovery/FeatureFileLocatorTests.cs
git commit -m "feat: discover feature files and derive EditMode/PlayMode from assembly"
```

---

### Task 7: Scenario step-list building (Background, Outline expansion, naming)

**Files:**
- Create: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Consumes: `PickleFeature`, `PickleScenario`, `PickleStep`, `PickleExamples` (Task 1)
- Produces:
  - `class PickleScenarioCase { string TestName; IReadOnlyList<PickleStep> Steps; }`
  - `static IReadOnlyList<PickleScenarioCase> ScenarioStepListBuilder.Build(PickleFeature feature, PickleScenario scenario)`
  - `class PickleOutlinePlaceholderException : Exception`

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Build_PrependsBackgroundSteps()
{
    var feature = new PickleFeature("Feature", new[] { Step("the game has started") }, new[] { PlainScenario });
    var cases = ScenarioStepListBuilder.Build(feature, PlainScenario);
    Assert.AreEqual("the game has started", cases[0].Steps[0].Text);
}

[Test]
public void Build_OneCasePerExamplesRow_WithSubstitutedPlaceholders()
{
    var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" },
        rows: new[] { Row("5"), Row("10") });
    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
    Assert.AreEqual(2, cases.Count);
    Assert.AreEqual("the player has 5 gold", cases[0].Steps[0].Text);
    Assert.AreEqual("the player has 10 gold", cases[1].Steps[0].Text);
}

[Test]
public void Build_NamesTestsFromScenarioTitleAndRowValues()
{
    var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" }, rows: new[] { Row("5") });
    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
    Assert.AreEqual("Gold pickup (amount: 5)", cases[0].TestName);
}

[Test]
public void Build_DisambiguatesIdenticalRows_WithANumericSuffix()
{
    var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "amount" },
        rows: new[] { Row("5"), Row("5") });
    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);
    Assert.AreNotEqual(cases[0].TestName, cases[1].TestName);
}

[Test]
public void Build_ThrowsPickleOutlinePlaceholderException_WhenRowMissingAReferencedColumn()
{
    var scenario = OutlineScenario("the player has <amount> gold", columns: new[] { "other" }, rows: new[] { Row("5") });
    Assert.Throws<PickleOutlinePlaceholderException>(() => ScenarioStepListBuilder.Build(EmptyFeature, scenario));
}
```

`PickleFeature`/`PickleScenario`/`PickleStep`/`PickleExamples` (Task 1) have no parameterless constructor or public setters — use their real constructors throughout. The brief's tests reference several helpers (`Step`, `PlainScenario`, `EmptyFeature`, `OutlineScenario`, `Row`) that are test-local and not otherwise specified; write them as:

```csharp
static PickleStep Step(string text) => new PickleStep("Given", text, null, null);
static PickleFeature EmptyFeature => new PickleFeature("Feature", Array.Empty<PickleStep>(), Array.Empty<PickleScenario>());
static PickleScenario PlainScenario => new PickleScenario("Plain scenario", new[] { Step("something happens") }, Array.Empty<string>(), null);
static string[] Row(params string[] values) => values;

static PickleScenario OutlineScenario(string stepText, string[] columns, string[][] rows)
{
    var exampleRows = rows.Select(row => (IReadOnlyDictionary<string, string>)columns
        .Zip(row, (col, val) => new KeyValuePair<string, string>(col, val))
        .ToDictionary(kv => kv.Key, kv => kv.Value)).ToList();
    return new PickleScenario("Gold pickup", new[] { Step(stepText) }, Array.Empty<string>(), new PickleExamples(columns, exampleRows));
}
```

(`Row` returns positional values; `OutlineScenario` zips them against `columns` to build each row's dictionary — this is why `Row("5")` paired with `columns: new[] { "other" }` in the last test produces a row keyed `"other"`, not `"amount"`, which is exactly what makes that test's referenced-but-missing-column scenario work.)

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `PickleScenarioCase` and `ScenarioStepListBuilder.Build`**

For a plain Scenario, return one case: Background steps followed by the scenario's own, test name = scenario title. For a Scenario Outline, return one case per Examples row: substitute every `<column>` token in each step's text with that row's value (throwing `PickleOutlinePlaceholderException` if a referenced column isn't in the row), and name the test `"<Scenario title> (col1: val1, col2: val2, ...)"`. If two cases in the same scenario produce the same name, append `" #2"`, `" #3"`, etc. in encounter order.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "feat: build concrete per-scenario step lists with stable test names"
```

---

### Task 8: Before/After scenario hooks

**Files:**
- Create: `Editor/Execution/HookRegistry.cs`
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Consumes: `ScenarioContainer` (Task 5)
- Produces:
  - `[AttributeUsage(AttributeTargets.Method)] class BeforeScenarioAttribute : Attribute`
  - `[AttributeUsage(AttributeTargets.Method)] class AfterScenarioAttribute : Attribute`
  - `class HookRegistry { void ScanAssembly(Assembly asm); IEnumerator RunBeforeScenario(ScenarioContainer container); IEnumerator RunAfterScenario(ScenarioContainer container); }`

Hook methods follow the same convention as step methods (Task 3): a hook
can return `void` (runs instantly) or `IEnumerator` (needs to wait across
frames — e.g. loading a scene before each scenario). `RunBeforeScenario`/
`RunAfterScenario` themselves return `IEnumerator` so `ScenarioRunner`
(Task 10) can `yield return` into them uniformly, whether or not any
individual hook actually yields.

- [ ] **Step 1: Write the failing tests**

```csharp
class FakeHooks
{
    public static List<string> Calls = new();
    [BeforeScenario] public void Before() => Calls.Add("before");
    [BeforeScenario] public IEnumerator BeforeThatWaits() { Calls.Add("before-wait-start"); yield return null; Calls.Add("before-wait-end"); }
    [AfterScenario] public void After() => Calls.Add("after");
}

[Test]
public void RunBeforeScenario_InvokesEveryBeforeScenarioMethod_PumpingCoroutineOnes()
{
    FakeHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanAssembly(typeof(FakeHooks).Assembly);

    var e = registry.RunBeforeScenario(new ScenarioContainer());
    while (e.MoveNext()) { }

    Assert.Contains("before", FakeHooks.Calls);
    Assert.AreEqual(new[] { "before", "before-wait-start", "before-wait-end" }, FakeHooks.Calls);
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `BeforeScenarioAttribute`, `AfterScenarioAttribute`, `HookRegistry`**

Scan the same way `StepRegistry` does (Task 3): reflect over methods carrying the attribute, resolve the declaring type through the given `ScenarioContainer` so a hook class can take the same constructor-injected context a step class would, invoke each method in turn, and if a given hook's result is an `IEnumerator`, pump it (`MoveNext`, `yield return Current`) the same way `ScenarioRunner` pumps a step.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: add Before/After scenario hooks"
```

---

### Task 9: Result recording and the pretty-text report

**Files:**
- Create: `Editor/Reporting/PickleStepResult.cs`
- Create: `Editor/Reporting/PickleScenarioResult.cs`
- Create: `Editor/Reporting/ReportAccumulator.cs`
- Create: `Editor/Reporting/PrettyReportWriter.cs`
- Create: `Editor/Reporting/PrettyReportCallbacks.cs`
- Test: `Tests/Editor/Reporting/PrettyReportWriterTests.cs`

**Interfaces:**
- Produces:
  - `readonly struct PickleStepResult { string StepText; bool Passed; string FailureMessage; }`
  - `class PickleScenarioResult { string FeatureName; string ScenarioTestName; List<PickleStepResult> Steps; bool Passed { get; } }`
  - `static class ReportAccumulator { void Record(PickleScenarioResult result); IReadOnlyList<PickleScenarioResult> Drain(); }`
  - `static class PrettyReportWriter { string Format(IReadOnlyList<PickleScenarioResult> results); void WriteToFile(IReadOnlyList<PickleScenarioResult> results, string filePath); }`

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Format_ListsFeatureScenarioAndEachStepWithPassFail()
{
    var result = new PickleScenarioResult
    {
        FeatureName = "Inventory pickup",
        ScenarioTestName = "Player picks up a gold coin",
        Steps = new List<PickleStepResult>
        {
            new(StepText: "the player is standing next to a gold coin", Passed: true, FailureMessage: null),
            new(StepText: "the player interacts with the coin", Passed: false, FailureMessage: "no step definition found"),
        }
    };

    var text = PrettyReportWriter.Format(new[] { result });

    StringAssert.Contains("Inventory pickup", text);
    StringAssert.Contains("Player picks up a gold coin", text);
    StringAssert.Contains("✔", text); // or another clear pass marker, builder's call
    StringAssert.Contains("no step definition found", text);
}

[Test]
public void Drain_ReturnsRecordedResultsAndClears()
{
    ReportAccumulator.Record(new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() });
    var drained = ReportAccumulator.Drain();
    Assert.AreEqual(1, drained.Count);
    Assert.AreEqual(0, ReportAccumulator.Drain().Count);
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement the result types, `ReportAccumulator`, `PrettyReportWriter.Format`/`WriteToFile`**

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Implement `PrettyReportCallbacks`**

A static, `[InitializeOnLoad]`-registered class that calls `UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.RegisterCallbacks`, and on `RunFinished` calls `PrettyReportWriter.WriteToFile(ReportAccumulator.Drain(), <a fixed path under the project's Logs or a configurable path — builder's call>)`. This step has no unit test — it's thin Unity glue over already-tested logic — so just build-verify it compiles.

- [ ] **Step 6: Commit**

```bash
git add Editor/Reporting Tests/Editor/Reporting
git commit -m "feat: record scenario results and write a pretty text report"
```

---

### Task 10: Scenario execution loop

**Files:**
- Create: `Editor/Execution/ScenarioRunner.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `StepRegistry.Match` (Task 3), `ArgumentExtractor.Extract` (Task 4), `ScenarioContainer` (Task 5), `PickleScenarioCase` (Task 7), `HookRegistry` (Task 8), `ReportAccumulator`/`PickleScenarioResult`/`PickleStepResult` (Task 9)
- Produces: `static IEnumerator ScenarioRunner.Run(PickleScenarioCase scenarioCase, string featureName, StepRegistry registry, ScenarioContainer container, HookRegistry hooks)`

- [ ] **Step 1: Write the failing tests**

```csharp
class RecordingSteps
{
    public static List<string> Calls = new();
    [Given(@"^step one$")] public void One() => Calls.Add("one");
    [When(@"^step two waits a frame$")] public IEnumerator Two() { Calls.Add("two-start"); yield return null; Calls.Add("two-end"); }
    [Then(@"^step three fails$")] public void Three() => throw new AssertionException("boom");
}

IEnumerator Drive(IEnumerator e) { while (e.MoveNext()) yield return e.Current; }

[Test]
public void Run_ExecutesStepsInOrder_AndPumpsCoroutineSteps()
{
    RecordingSteps.Calls.Clear();
    var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step two waits a frame") });

    var e = Drive(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry()));
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "one", "two-start", "two-end" }, RecordingSteps.Calls);
}

[Test]
public void Run_RecordsEachStepResult_AndRethrowsOnFailure()
{
    ReportAccumulator.Drain(); // clear
    var registry = new StepRegistry(); registry.ScanAssembly(typeof(RecordingSteps).Assembly);
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step one"), Step("step three fails") });

    Assert.Throws<AssertionException>(() =>
    {
        var e = ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry());
        while (e.MoveNext()) { }
    });

    var recorded = ReportAccumulator.Drain()[0];
    Assert.IsTrue(recorded.Steps[0].Passed);
    Assert.IsFalse(recorded.Steps[1].Passed);
}
```

`PickleScenarioCase` (Task 7) has no parameterless constructor or public setters — use its real constructor (`PickleScenarioCase(string testName, IReadOnlyList<PickleStep> steps)`) as shown above. `Step(text)` is a test-local helper, not otherwise specified — write it using Task 1's real `PickleStep` constructor: `static PickleStep Step(string text) => new PickleStep("Given", text, null, null);`.

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `ScenarioRunner.Run`**

`yield return` into `hooks.RunBeforeScenario(container)` (Task 8's `IEnumerator`-returning hook runner — pumping it the same way a step is pumped, since a hook may itself need frames), then for each step in order: match it, resolve its declaring type from `container`, extract arguments, invoke. If the result is an `IEnumerator`, pump it with `MoveNext()`, `yield return`ing `Current` each time. Record a `PickleStepResult` per step as it finishes (or fails). On any exception from matching, extraction, or invocation, record the failing step's result, `yield return` into `hooks.RunAfterScenario(container)`, push the finished `PickleScenarioResult` to `ReportAccumulator.Record`, and rethrow so the generated NUnit test still fails normally. On success of every step, still run `RunAfterScenario` the same way and record the (passing) result before returning.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: run a scenario's steps in order, recording results"
```

---

### Task 11: Built-in `Eventually` retry step

**Files:**
- Create: `Editor/Execution/BuiltInSteps/IStepClock.cs`
- Create: `Editor/Execution/BuiltInSteps/UnityStepClock.cs`
- Create: `Editor/Execution/BuiltInSteps/EventuallySteps.cs`
- Test: `Tests/Editor/Execution/EventuallyStepsTests.cs`

**Interfaces:**
- Consumes: `StepRegistry` (Task 3), `ArgumentExtractor` (Task 4), `ScenarioContainer` (Task 5)
- Produces:
  - `interface IStepClock { float Now { get; } }`
  - `class UnityStepClock : IStepClock` (backed by `UnityEngine.Time.time`)
  - `class EventuallySteps { [Then(@"^eventually (.*) within (\d+) seconds?$")] IEnumerator Eventually(string innerStepText, int timeoutSeconds); }`, constructed with `(StepRegistry, ScenarioContainer, IStepClock)`

- [ ] **Step 1: Write the failing tests**

```csharp
class FakeClock : IStepClock { public float Now { get; set; } }

class FlakyThenPassingSteps
{
    public static int Attempts;
    [Then(@"^the gate opens$")] public void Check() { Attempts++; if (Attempts < 3) throw new AssertionException("not yet"); }
}

[Test]
public void Eventually_RetriesUntilInnerStepPasses()
{
    FlakyThenPassingSteps.Attempts = 0;
    var registry = new StepRegistry(); registry.ScanAssembly(typeof(FlakyThenPassingSteps).Assembly);
    var clock = new FakeClock();
    var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

    var e = steps.Eventually("the gate opens", 5);
    while (e.MoveNext()) clock.Now += 0.1f;

    Assert.AreEqual(3, FlakyThenPassingSteps.Attempts);
}

class AlwaysFailingSteps
{
    [Then(@"^always fails$")] public void Check() => throw new AssertionException("never passes");
}

[Test]
public void Eventually_ThrowsTimeoutException_WhenInnerStepNeverPasses()
{
    var registry = new StepRegistry(); registry.ScanAssembly(typeof(AlwaysFailingSteps).Assembly);
    var clock = new FakeClock();
    var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

    Assert.Throws<TimeoutException>(() =>
    {
        var e = steps.Eventually("always fails", 1);
        while (e.MoveNext()) clock.Now += 0.5f;
    });
}
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `IStepClock`, `UnityStepClock`, `EventuallySteps`**

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/BuiltInSteps Tests/Editor/Execution/EventuallyStepsTests.cs
git commit -m "feat: add built-in eventually-within-N-seconds retry step"
```

---

### Task 12: `GherkinSuiteAttribute` — building the NUnit test tree

**Files:**
- Create: `Editor/Execution/GherkinSuiteAttribute.cs`
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: `GherkinDocumentLoader.Load` (Task 1), `FeatureFileLocator` (Task 6), `ScenarioStepListBuilder.Build` (Task 7), `ScenarioRunner.Run` (Task 10)
- Produces: `class GherkinSuiteAttribute : Attribute, IFixtureBuilder { IEnumerable<TestSuite> BuildFrom(ITypeInfo typeInfo); }`

- [ ] **Step 1: Write the failing tests**

```csharp
[GherkinSuite] class MarkerForTest { }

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
```

`WriteTempFeature`/`DeleteTempFeature` are test-local helpers, not otherwise specified; write them reusing Task 6's established assembly-folder-resolution pattern so the temp file lands where `FeatureFileLocator.FindFeatureFiles` will actually look:

```csharp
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
```

- [ ] **Step 2: Run tests, verify they fail**

- [ ] **Step 3: Implement `GherkinSuiteAttribute.BuildFrom`**

For each feature file `FeatureFileLocator.FindFeatureFiles` returns for `typeInfo.Assembly`: try `GherkinDocumentLoader.Load`; on success, for each Scenario call `ScenarioStepListBuilder.Build`. For each resulting `PickleScenarioCase`, build its `TestMethod` the same way Unity's own `UnityTestAttribute` builds one (`UnityEngine.TestTools.UnityTestAttribute.CreateTestMethod`, in the locally-cached `com.unity.test-framework` package, is the reference to copy): call `NUnit.Framework.Internal.Builders.NUnitTestCaseBuilder.BuildTestMethod(method, suite, parms)` where `method` is an `IMethodInfo` wrapping one real, private `IEnumerator RunPickleScenario(PickleScenarioCase scenarioCase)` helper method that calls `ScenarioRunner.Run` with a fresh `StepRegistry`/`ScenarioContainer`/`HookRegistry` built from the assembly, and `parms` carries that case's `scenarioCase` as its single argument (the same way a `[TestCaseSource]` test's parameters are supplied). Set `parms.HasExpectedResult = true` before the build call and clear it after, exactly as `UnityTestAttribute` does — NUnit's builder otherwise rejects an `IEnumerator`-returning method. This is what makes `test.Method.ReturnType.Type == typeof(IEnumerator)` hold for the built `TestMethod`, which is what actually gets Unity's `WorkItemFactory` to pump it across frames; building a disconnected/synthetic `TestMethod` that merely *calls* something returning `IEnumerator` without this real backing method would not work. Attach each of the scenario's (and the feature's) tags to the generated `TestMethod` via `test.Properties.Add("Category", tag)`. After building every case for a feature, check the flattened list of test names for duplicates across *different* Scenarios (Task 7 already disambiguates rows within one Scenario Outline, but can't see across Scenarios) and append the same `" #2"`-style numeric suffix to any that still collide. On a `PickleParseException`, instead add a single `TestMethod` to that file's suite that always fails with the parser's message — so one malformed file doesn't prevent every other file's suite from being built.

- [ ] **Step 4: Run tests, verify they pass**

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "feat: fan out feature files into dynamically-built NUnit test suites"
```

---

### Task 13: One-time setup tooling and the PlayMode test assembly

**Files:**
- Create: `Editor/Tooling/GherkinSuiteScaffolder.cs`
- Create: `Tests/PlayMode/com.hamersoft.pickle.Tests.PlayMode.asmdef`
- Modify: `Tests/Editor/com.hamersoft.pickle.Tests.Editor.asmdef` (add a `[GherkinSuite]` marker class if one isn't already present from Task 12's tests)

**Interfaces:**
- Produces: a `MenuItem` (e.g. `Pickle/Add Gherkin Suite Marker`) that, run with a test assembly folder selected in the Project window, writes a one-line `[GherkinSuite] public class <AssemblyName>GherkinSuite { }` file into that folder.

- [ ] **Step 1: Implement `GherkinSuiteScaffolder`**

No unit test — this is an Editor-menu convenience over already-tested machinery (`GherkinSuiteAttribute`, Task 12). Verify manually: running the menu item in a test assembly folder creates the expected file.

- [ ] **Step 2: Create `Tests/PlayMode/com.hamersoft.pickle.Tests.PlayMode.asmdef`**

A standard Unity PlayMode test assembly (Test Assemblies checked, no platform restriction), referencing the main `com.hamersoft.pickle.Editor` assembly plus `UnityEngine.TestRunner`/`UnityEditor.TestRunner` the same way `Tests/Editor`'s asmdef already does.

- [ ] **Step 3: Commit**

```bash
git add Editor/Tooling/GherkinSuiteScaffolder.cs Tests/PlayMode/com.hamersoft.pickle.Tests.PlayMode.asmdef
git commit -m "feat: add Gherkin suite marker scaffolding and a PlayMode test assembly"
```

---

### Task 14: End-to-end smoke test

**Files:**
- Create: `Tests/PlayMode/EndToEnd/SampleFeatures/GoldPickup.feature`
- Create: `Tests/PlayMode/EndToEnd/SampleSteps/GoldPickupSteps.cs`
- Create: `Tests/PlayMode/EndToEnd/PickleSmokeTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 1–13.

- [ ] **Step 1: Write `GoldPickup.feature`**

```gherkin
Feature: Gold pickup

  Scenario Outline: Player picks up gold
    Given the player has <starting> gold
    When the player waits one frame
    Then the player's gold count is <starting>

    Examples:
      | starting |
      | 0        |
      | 5        |
```

- [ ] **Step 2: Write `GoldPickupSteps.cs`** with `[Given]`/`[When]`/`[Then]` methods matching the feature above — the `When` step must `yield return null` at least once, so this only passes under a real running Play Mode loop.

- [ ] **Step 3: Add the one-time `[GherkinSuite]` marker to the PlayMode test assembly** (via the Task 13 menu item or by hand).

- [ ] **Step 4: Run the Unity Test Runner (PlayMode) via batch mode**

Run: `Unity -batchmode -runTests -testPlatform PlayMode -projectPath <path> -testResults <path>/results.xml`
Expected: two tests under "Gold pickup", named with their `starting` value (e.g. `Player picks up gold (starting: 0)` / `(starting: 5)`), both passing.

- [ ] **Step 5: Confirm the pretty-text report was written**

Open the report file `PrettyReportCallbacks` wrote to; confirm it lists "Gold pickup", both scenario names, and every step as passed.

- [ ] **Step 6: Commit**

```bash
git add Tests/PlayMode/EndToEnd
git commit -m "test: add end-to-end Gherkin smoke test covering Outline and multi-frame steps"
```
