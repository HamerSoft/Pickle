# Suggest a Step-Definition Snippet for a Missing Step Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** When a scenario hits a missing step, append a ready-to-paste `[Given]`/`[When]`/`[Then]` method stub to the failure, visible both in the Test Runner window and the Pickle text report.

**Architecture:** A new standalone `MissingStepSnippetGenerator` wraps the vendored `CucumberExpressionGenerator` (already shipped in `Plugins/CucumberExpressions.dll`) to turn a keyword + step text into stub text. `PickleMissingStepException` gets a mutable `Snippet` property and an overridden `Message` so the same exception instance carries the decoration through to both output surfaces. `StepRegistry.Match` is untouched; the two places that already catch `PickleMissingStepException` (`ScenarioRunner`, `EventuallySteps`) set `Snippet` with the keyword/text pairing each already has in scope. A one-time keyword-resolution pass in `ScenarioStepListBuilder.Build` turns `And`/`But` into the real preceding `Given`/`When`/`Then` so the attribute in the stub is never wrong.

**Tech Stack:** C#, Unity Editor (NUnit test framework), vendored `Plugins/CucumberExpressions.dll` (official Cucumber Expressions library).

**Spec:** `docs/superpowers/specs/2026-11-17-missing-step-snippet-design.md`

## Global Constraints

- Delegate all number/quoted-string detection to the vendored `CucumberExpressionGenerator` - no hand-rolled heuristic.
- Show only the generator's first candidate expression (`GenerateExpressions(text)[0]`), never every candidate.
- Every generated attribute is `[Given]`, `[When]`, or `[Then]` - there is no `[And]`/`[But]` attribute.
- `{word}`'s `UseForSnippets` must be `false` so ordinary English words are never turned into placeholders; `{int}`/`{float}`/`{string}` stay `true`. One shared registry instance (`StepPatternCompiler.Registry`) backs both matching/compiling and snippet generation.
- The snippet is threaded through the *same* `PickleMissingStepException` instance that's rethrown - no new exception type, no second message-building path for the report vs. the Test Runner.
- No localized (non-English) Gherkin keyword support.

## Review Focus

- A missing step whose text is entirely a placeholder-worthy token (e.g. a bare `"42"`) leaves nothing to build a method name from after placeholders are stripped - the stub must still have a valid identifier, not an empty or malformed one. (Task 2)
- A step chain spans the Background→Scenario boundary (Background ends with a concrete keyword, Scenario's first step is `And`) - the resolved keyword must carry across that boundary, not reset. (Task 4)
- A malformed feature file's very first step is itself `And`/`But` - resolution must not crash or leave an unresolved keyword in the stub's attribute. (Task 4)
- A missing step is discovered *through* `EventuallySteps.Eventually` - the snippet must describe the actual missing inner step text/keyword, not the outer `"eventually ... within ... seconds"` step that wraps it. (Task 6)
- Ordinary English words in step text (the common case - most steps are mostly words, not numbers/quotes) must never show up as `{word}` placeholders in the generated snippet. (Task 2)

---

## Task 1: Per-instance `UseForSnippets`, shared registry exposed

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs`
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`

**Interfaces:**
- Produces: `StepPatternCompiler.Registry` becomes `internal static readonly IParameterTypeRegistry` (was `private`), usable from `Editor/Discovery/MissingStepSnippetGenerator.cs` (Task 2) and from `Tests.Editor` (already covered by the existing `InternalsVisibleTo` in `Editor/AssemblyInfo.cs`).

- [ ] **Step 1: Write the failing test**

```csharp
[Test]
public void Registry_MarksWordAsNotUseableForSnippets_ButKeepsTheOtherThreeTypesUseable()
{
    Assert.IsFalse(StepPatternCompiler.Registry.LookupByTypeName("word").UseForSnippets);
    Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("int").UseForSnippets);
    Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("float").UseForSnippets);
    Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("string").UseForSnippets);
}
```

- [ ] **Step 2: Run test to verify it fails**

Run the test via Unity's Test Runner (EditMode, `StepPatternCompilerTests`).
Expected: FAIL to compile - `StepPatternCompiler.Registry` is `private`, not accessible from the test assembly.

- [ ] **Step 3: Implement the change in `Editor/Parsing/StepPatternCompiler.cs`**

- Change `private static readonly IParameterTypeRegistry Registry = new BuiltInParameterTypeRegistry();` to `internal static readonly IParameterTypeRegistry Registry = new BuiltInParameterTypeRegistry();`.
- In the nested `BuiltInParameterType` class: add a `bool useForSnippets` constructor parameter and back `public bool UseForSnippets { get; }` with it (replacing the hardcoded `=> true`).
- In `BuiltInParameterTypeRegistry`'s `_parameterTypes` list: pass `useForSnippets: true` for the `int`, `float`, and `string` entries, and `useForSnippets: false` for the `word` entry.

- [ ] **Step 4: Run test to verify it passes**

Run the same test. Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs
git commit -m "feat: let word stay a matcher type without being snippet-eligible"
```

---

## Task 2: `MissingStepSnippetGenerator`

**Files:**
- Create: `Editor/Discovery/MissingStepSnippetGenerator.cs`
- Test: Create `Tests/Editor/Discovery/MissingStepSnippetGeneratorTests.cs`

**Interfaces:**
- Consumes: `StepPatternCompiler.Registry` (Task 1).
- Produces: `MissingStepSnippetGenerator.Generate(string keyword, string stepText) : string` - used by Task 5 (`ScenarioRunner`) and Task 6 (`EventuallySteps`).

- [ ] **Step 1: Write the failing tests**

```csharp
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class MissingStepSnippetGeneratorTests
    {
        [Test]
        public void Generate_TypesIntAndFloatPlaceholders_AndNamesTheMethodFromTheLiteralWords()
        {
            var result = MissingStepSnippetGenerator.Generate("Then",
                "the sphere rotates to 45 degrees over 1.5 seconds");

            StringAssert.Contains(
                "[Then(\"the sphere rotates to {int} degrees over {float} seconds\")]", result);
            StringAssert.Contains(
                "public void ThenTheSphereRotatesToDegreesOverSeconds(int int1, double float1)", result);
        }

        [Test]
        public void Generate_TypesAQuotedToken_AsString()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "the player is named \"Bob\"");

            StringAssert.Contains("[Given(\"the player is named {string}\")]", result);
            StringAssert.Contains("public void GivenThePlayerIsNamed(string string1)", result);
        }

        [Test]
        public void Generate_ProducesAZeroParameterStub_ForStepTextWithNoPlaceholders()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "a sphere is in the scene");

            StringAssert.Contains("[Given(\"a sphere is in the scene\")]", result);
            StringAssert.Contains("public void GivenASphereIsInTheScene()", result);
        }

        [Test]
        public void Generate_FallsBackToKeywordPlusStep_WhenTheWholeTextIsOnePlaceholder()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "42");

            StringAssert.Contains("[Given(\"{int}\")]", result);
            StringAssert.Contains("public void GivenStep(int int1)", result);
        }

        [Test]
        public void Generate_PrefersIntOverFloat_ForEveryAmbiguousNumericToken()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "the player has 5 gold and 3 gems");

            StringAssert.Contains("[Given(\"the player has {int} gold and {int} gems\")]", result);
            StringAssert.Contains(
                "public void GivenThePlayerHasGoldAndGems(int int1, int int2)", result);
        }

        [Test]
        public void Generate_IncludesAThrowingBody()
        {
            var result = MissingStepSnippetGenerator.Generate("Given", "a sphere is in the scene");

            StringAssert.Contains("throw new NotImplementedException();", result);
        }
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run `MissingStepSnippetGeneratorTests` via the Test Runner.
Expected: FAIL to compile - `MissingStepSnippetGenerator` does not exist yet.

- [ ] **Step 3: Implement `MissingStepSnippetGenerator.Generate(string keyword, string stepText) : string` in `Editor/Discovery/MissingStepSnippetGenerator.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CucumberExpressions.Generation;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    internal static class MissingStepSnippetGenerator
    {
        public static string Generate(string keyword, string stepText)
        {
            var expression = new CucumberExpressionGenerator(StepPatternCompiler.Registry)
                .GenerateExpressions(stepText)[0];
            // build parameter list and method name from expression.GetSource(),
            // expression.GetParameterTypes(), expression.GetParameterNames() - see below
        }
    }
}
```

- `GetParameterTypes()` returns `IParameterType[]` (each `.ParameterType` is `typeof(int)`, `typeof(double)`, or `typeof(string)` - never `typeof(string)` for `word`, since Task 1 excluded it); map each to its C# keyword via a small `Dictionary<Type, string>` (`int`→`"int"`, `double`→`"double"`, `string`→`"string"`) rather than `Type.Name` (which would print `Int32`/`Double`/`String`).
- `GetParameterNames()` returns the matching `List<string>`, already de-duplicated and C#-keyword-escaped by the vendored library (confirmed empirically: a lone `{string}` placeholder's name comes back as `string1`, not the bare keyword `string`).
- Method name: strip every `{...}` run (regex `\{[^{}]*\}`) out of `GetSource()` entirely, split what's left on runs of non-alphanumeric characters (regex `[^A-Za-z0-9]+`), capitalize each remaining token's first letter and lowercase the rest, concatenate, and prepend `keyword`. If nothing is left after stripping, use `keyword + "Step"`.
- Return exactly:
  ```
  [{keyword}("{source}")]
  public void {methodName}({parameters})
  {
      throw new NotImplementedException();
  }
  ```
  with `{parameters}` a comma-separated `"{type} {name}"` list (empty when there are no placeholders).

- [ ] **Step 4: Run tests to verify they pass**

Run `MissingStepSnippetGeneratorTests` again. Expected: PASS, all six tests.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/MissingStepSnippetGenerator.cs Tests/Editor/Discovery/MissingStepSnippetGeneratorTests.cs
git commit -m "feat: generate a step-definition snippet from a step's text"
```

---

## Task 3: `PickleMissingStepException.Snippet`

**Files:**
- Modify: `Editor/Discovery/StepRegistry.cs`
- Test: `Tests/Editor/Discovery/StepRegistryTests.cs`

**Interfaces:**
- Produces: `PickleMissingStepException.Snippet { get; set; }` (nullable `string`); overridden `Message` reads it. Used by Task 5 and Task 6.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void PickleMissingStepException_Message_IsUnchanged_WhenSnippetIsNeverSet()
{
    var exception = new PickleMissingStepException("a thing happens");
    Assert.AreEqual("No step definition matches step text: \"a thing happens\"", exception.Message);
}

[Test]
public void PickleMissingStepException_Message_AppendsTheSnippet_WhenSnippetIsSet()
{
    var exception = new PickleMissingStepException("a thing happens")
    {
        Snippet = "[Given(\"a thing happens\")]"
    };

    StringAssert.Contains("No step definition matches step text: \"a thing happens\"", exception.Message);
    StringAssert.Contains("[Given(\"a thing happens\")]", exception.Message);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run `StepRegistryTests`. Expected: FAIL to compile - `PickleMissingStepException` has no `Snippet` property.

- [ ] **Step 3: Implement the change in `Editor/Discovery/StepRegistry.cs`**

In `PickleMissingStepException` (currently just a constructor calling `base(...)`):

```csharp
public class PickleMissingStepException : Exception
{
    public PickleMissingStepException(string stepText)
        : base($"No step definition matches step text: \"{stepText}\"") { }

    /// <summary>Set by whichever caller decorates this exception with a generated step-definition stub.</summary>
    public string Snippet { get; set; }

    public override string Message => Snippet == null ? base.Message : base.Message + "\n\n" + Snippet;
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run `StepRegistryTests` again. Expected: PASS, including the two new tests and every pre-existing one unmodified.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/StepRegistry.cs Tests/Editor/Discovery/StepRegistryTests.cs
git commit -m "feat: let PickleMissingStepException carry a generated snippet"
```

---

## Task 4: Keyword resolution in `ScenarioStepListBuilder`

**Files:**
- Modify: `Editor/Execution/ScenarioStepListBuilder.cs`
- Test: `Tests/Editor/Execution/ScenarioStepListBuilderTests.cs`

**Interfaces:**
- Produces: every `PickleStep.Keyword` inside a `PickleScenarioCase` built by `ScenarioStepListBuilder.Build` is one of exactly `"Given"`, `"When"`, `"Then"` - never `"And"`, `"But"`, `"*"`, or any other raw form. Relied on by Task 5.

- [ ] **Step 1: Write the failing tests**

Add a second `Step` helper overload and three tests:

```csharp
static PickleStep Step(string keyword, string text) => new PickleStep(keyword, text, null, null);

[Test]
public void Build_ResolvesAndToThePrecedingConcreteKeyword()
{
    var scenario = new PickleScenario("S", new[]
    {
        Step("Given", "a"), Step("And", "b"), Step("When", "c"), Step("And", "d")
    }, Array.Empty<string>(), null);

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual(new[] { "Given", "Given", "When", "When" },
        cases[0].Steps.Select(s => s.Keyword).ToArray());
}

[Test]
public void Build_ResolvesAScenarioSStepAcrossTheBackgroundBoundary()
{
    var feature = new PickleFeature("F", new[] { Step("Given", "bg step") }, new[] { PlainScenario });
    var scenario = new PickleScenario("S", new[] { Step("And", "continues background") },
        Array.Empty<string>(), null);

    var cases = ScenarioStepListBuilder.Build(feature, scenario);

    Assert.AreEqual("Given", cases[0].Steps[1].Keyword);
}

[Test]
public void Build_DefaultsToGiven_WhenTheVeryFirstStepIsItselfAContinuationKeyword()
{
    var scenario = new PickleScenario("S", new[] { Step("And", "weird leading and") },
        Array.Empty<string>(), null);

    var cases = ScenarioStepListBuilder.Build(EmptyFeature, scenario);

    Assert.AreEqual("Given", cases[0].Steps[0].Keyword);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run `ScenarioStepListBuilderTests`. Expected: FAIL - the first test's assertion sees the raw `"And"`/`"When"`/`"And"` keywords unchanged; the second and third fail the same way (raw `"And"` instead of the resolved keyword).

- [ ] **Step 3: Implement the resolution pass in `Editor/Execution/ScenarioStepListBuilder.cs`**

Add a private static method:

```csharp
private static IReadOnlyList<PickleStep> ResolveKeywords(IReadOnlyList<PickleStep> steps)
{
    var resolved = new List<PickleStep>(steps.Count);
    var current = "Given";
    foreach (var step in steps)
    {
        var trimmed = step.Keyword?.Trim();
        if (string.Equals(trimmed, "Given", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "When", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Then", StringComparison.OrdinalIgnoreCase))
        {
            current = char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1).ToLowerInvariant();
        }
        resolved.Add(new PickleStep(current, step.Text, step.Table, step.DocString));
    }
    return resolved;
}
```

Change `Build` to compute the concatenated Background+Scenario step list once, resolve it, and reuse it for both the plain and Outline branches:

```csharp
public static IReadOnlyList<PickleScenarioCase> Build(PickleFeature feature, PickleScenario scenario)
{
    var steps = ResolveKeywords(feature.Background.Concat(scenario.Steps).ToList());

    if (scenario.Examples == null)
    {
        return new[] { new PickleScenarioCase(scenario.Name, steps) };
    }

    var cases = new List<PickleScenarioCase>();
    var usedNames = new HashSet<string>();
    for (var i = 0; i < scenario.Examples.Rows.Count; i++)
    {
        var row = scenario.Examples.Rows[i];
        var rowSteps = steps.Select(step => Substitute(step, row)).ToList();
        var name = UniqueName(BuildName(scenario.Name, scenario.Examples.Columns, row), usedNames);
        cases.Add(new PickleScenarioCase(name, rowSteps, scenario.Examples.TagsForRow(i)));
    }
    return cases;
}
```

(`Substitute` is unchanged - it already passes `step.Keyword` through verbatim, which now holds the resolved value.)

- [ ] **Step 4: Run tests to verify they pass**

Run `ScenarioStepListBuilderTests` again. Expected: PASS, including all pre-existing tests (`Build_PrependsBackgroundSteps`, the Outline tests, etc.) unmodified.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioStepListBuilder.cs Tests/Editor/Execution/ScenarioStepListBuilderTests.cs
git commit -m "feat: resolve And/But steps to their real preceding keyword"
```

---

## Task 5: Wire the snippet into `ScenarioRunner`

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs:199-204`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `MissingStepSnippetGenerator.Generate(string, string)` (Task 2), `PickleMissingStepException.Snippet` (Task 3), resolved `PickleStep.Keyword` (Task 4 - though this task's own test constructs `PickleStep` directly with an already-resolved keyword, exactly like the file's existing `Step` helper does).

- [ ] **Step 1: Write the failing test**

```csharp
[Test]
public void Run_AppendsASnippet_ToAMissingStepFailure()
{
    ReportAccumulator.Drain();
    var registry = new StepRegistry(); // nothing scanned - every step is missing
    var scenarioCase = new PickleScenarioCase("t",
        new[] { Step("the sphere rotates to 45 degrees over 1.5 seconds") });

    var thrown = Assert.Throws<PickleMissingStepException>(() =>
    {
        var e = ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), new HookRegistry());
        while (e.MoveNext()) { }
    });

    StringAssert.Contains(
        "[Given(\"the sphere rotates to {int} degrees over {float} seconds\")]", thrown.Message);
    ReportAccumulator.Drain();
}
```

(`Step(text)` is the file's existing helper: `new PickleStep("Given", text, null, null)`.)

- [ ] **Step 2: Run test to verify it fails**

Run `ScenarioRunnerTests`. Expected: FAIL - `thrown.Message` is just the plain "No step definition matches..." text, no snippet.

- [ ] **Step 3: Implement the change in `Editor/Execution/ScenarioRunner.cs`**

In the existing catch block around line 199:

```csharp
catch (Exception e)
{
    failure = CoroutineRunner.Unwrap(e);
    if (failure is PickleMissingStepException missing)
        missing.Snippet = MissingStepSnippetGenerator.Generate(step.Keyword, step.Text);
    stepResults.Add(new PickleStepResult(step.Text, false, failure.Message));
    break;
}
```

- [ ] **Step 4: Run test to verify it passes**

Run `ScenarioRunnerTests` again. Expected: PASS, including every pre-existing test in the file unmodified.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: append a step-definition snippet to a missing-step scenario failure"
```

---

## Task 6: Wire the snippet into `EventuallySteps`

**Files:**
- Modify: `Editor/Execution/BuiltInSteps/EventuallySteps.cs:42`
- Test: `Tests/Editor/Execution/EventuallyStepsTests.cs`

**Interfaces:**
- Consumes: `MissingStepSnippetGenerator.Generate(string, string)` (Task 2), `PickleMissingStepException.Snippet` (Task 3).

- [ ] **Step 1: Write the failing test**

```csharp
[Test]
public void Eventually_DecoratesAMissingInnerStep_WithASnippetForTheInnerTextAndThenKeyword()
{
    var registry = new StepRegistry(); // nothing scanned
    var clock = new FakeClock();
    var steps = new EventuallySteps(registry, new ScenarioContainer(), clock);

    var thrown = Assert.Throws<PickleMissingStepException>(() =>
    {
        var e = steps.Eventually("the gate is 5 percent open", 5);
        while (e.MoveNext()) { }
    });

    StringAssert.Contains("[Then(\"the gate is {int} percent open\")]", thrown.Message);
}
```

- [ ] **Step 2: Run test to verify it fails**

Run `EventuallyStepsTests`. Expected: FAIL - `thrown.Message` has no snippet (the exception propagates completely undecorated today).

- [ ] **Step 3: Implement the change in `Editor/Execution/BuiltInSteps/EventuallySteps.cs`**

Replace the single line at line 42 (`var binding = _registry.Match(innerStepText);`) with:

```csharp
StepBinding binding;
try
{
    binding = _registry.Match(innerStepText);
}
catch (PickleMissingStepException missing)
{
    missing.Snippet = MissingStepSnippetGenerator.Generate("Then", innerStepText);
    throw;
}
```

(The hardcoded `"Then"` matches the keyword `Eventually` already uses two lines below, when it builds the `PickleStep` passed to `ArgumentExtractor.Extract`.)

- [ ] **Step 4: Run test to verify it passes**

Run `EventuallyStepsTests` again. Expected: PASS, including every pre-existing test in the file unmodified (in particular `Eventually_MatchesTheInnerStepBindingOnlyOnce_AcrossMultipleRetries`, which pins that `Match` is still called exactly once).

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/BuiltInSteps/EventuallySteps.cs Tests/Editor/Execution/EventuallyStepsTests.cs
git commit -m "feat: decorate a missing eventually-wrapped step with its own snippet"
```
