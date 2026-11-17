---
title: Suggest a step-definition snippet for a missing step
date: 2026-11-17
reporter: Ruben Hamers
status: design
---

# Suggest a step-definition snippet for a missing step

## Intent and why

From `Pickle/boards/backlog/in-progress/suggest-a-step-definition-snippet-for-a-missing-step.md`:
today, `PickleMissingStepException` just echoes the step's raw text back.
Getting from "wrote a Gherkin step" to "have a compiling step method" is
entirely manual, which is the single biggest first-five-minutes friction
point for a BDD tool whose whole pitch is fast onboarding.

Every mainstream Cucumber implementation prints a ready-to-paste method
stub for an undefined step. This spec adds the same thing to Pickle's
missing-step failure.

## Goals

- A missing step's failure message (wherever it's shown) includes a
  ready-to-paste `[Given]`/`[When]`/`[Then]` method stub: the right
  attribute, a Cucumber Expression derived from the step text, and a
  method signature with one typed parameter per placeholder.
- The stub shows up both in the Test Runner's live failure output and in
  the Pickle text report, with no separate plumbing for each.
- `And`/`But` steps get the correct *resolved* keyword in their stub, not
  a literal "And"/"But" (there's no `[And]`/`[But]` attribute).

## Non-goals

- No custom number/quoted-string detection heuristic - delegate entirely
  to the vendored Cucumber Expressions library's own generator (see
  Approaches).
- No attempt to pick a unique method name against whatever class the
  stub gets pasted into - it's a suggestion, not a code-gen target.
- No localized (non-English) Gherkin keyword support - Pickle's
  `[Given]`/`[When]`/`[Then]` attributes are English-only today already;
  this spec doesn't change that.
- Showing every candidate expression when a token is genuinely ambiguous
  between parameter types - show only the generator's first/best guess.

## Constraint discovered mid-design

The vendored `Plugins/CucumberExpressions.dll` already ships Cucumber's
own snippet generator:
`CucumberExpressions.Generation.CucumberExpressionGenerator.GenerateExpressions(string text)`,
returning `GeneratedExpression[]`, each with `GetSource()` (the Cucumber
Expression text, placeholders already substituted),
`GetParameterTypes()` (`IParameterType[]`, already resolved to `int`,
`double`, `string`), and `GetParameterNames()` (suggested parameter
names, already de-duplicated and C#-keyword-safe). This is the same
algorithm Cucumber-JVM/behave use. It settles the card's two open
questions about expression style and detection aggressiveness: use the
vendored generator as-is.

## Approaches considered

**Where the snippet-building logic lives:**

1. Teach `StepRegistry.Match` the step's keyword and have it build the
   snippet itself when it throws `PickleMissingStepException`. Rejected:
   changes `Match`'s signature, rippling into `ScenarioRunner.cs:194`,
   `EventuallySteps.cs:42` (which only has a bare `innerStepText`, not a
   real step), and every call in `StepRegistryTests.cs`.
2. Generate the snippet only when rendering the text report. Rejected:
   misses the live Test Runner window, which both existing output paths
   (`PickleStepResult.Message` and the rethrown exception's `Message`)
   already read from the same `Exception.Message` - so splitting the two
   outputs apart here would be new, pointless asymmetry.
3. **Chosen**: keep `StepRegistry.Match(string)` exactly as it is. A
   standalone `MissingStepSnippetGenerator` class takes a keyword and a
   step text and returns stub text; whichever call site already catches
   `PickleMissingStepException` decorates it. Composition over coupling
   matching/snippet-building together; zero changes to `StepRegistry`'s
   public surface or its existing tests.

## Decisions

### Keyword resolution (`And`/`But` → the real keyword)

`PickleStep.Keyword` currently carries the raw Gherkin keyword as
written. Nothing in the codebase reads `.Keyword` today (confirmed via
search), so it's safe to normalize it in place rather than add a
parallel field.

`ScenarioStepListBuilder.Build` is the one place that already assembles
the full, correctly-ordered step list (`feature.Background.Concat(scenario.Steps)`,
and the Outline `Substitute` path). After building that list, walk it
once: track the last concrete `Given`/`When`/`Then` seen (trimmed,
case-insensitive compare, canonicalized to exactly `"Given"`, `"When"`,
or `"Then"`); any other keyword (`And`, `But`, `*`, anything
unrecognized) inherits it. A list whose first step is itself `And`/`But`
(a malformed feature file) defaults to `"Given"` - matching the
degenerate-case fallback other Cucumber tooling uses.

### `MissingStepSnippetGenerator` (new, `Editor/Discovery/`)

Signature: `string Generate(string keyword, string stepText)` - takes
two strings, not a `PickleStep`, so a call site can supply whatever
keyword/text pairing is actually correct for it (see `EventuallySteps`
below), without fabricating a fake step.

1. `StepPatternCompiler`'s existing `BuiltInParameterTypeRegistry`
   instance (currently `private static readonly Registry`) becomes
   `internal static`, so both this generator and `StepPatternCompiler`
   share one registry of `{int}`/`{float}`/`{word}`/`{string}` instead of
   two independently-constructed ones that could silently drift apart.

   Verified empirically against the real vendored generator: `{word}`'s
   `IParameterType.UseForSnippets` is currently hardcoded `=> true` on
   `BuiltInParameterType`, and `{word}`'s regex (`[^\s]+`) matches any
   non-whitespace token - so left as-is, the generator parameterizes
   almost every ordinary English word into `{word}`, producing
   `[Then("{word} {word} {word} {word} {int} {word} {word} {float}
   {word}")]` for the worked example below instead of the intended
   result. `UseForSnippets` is never read by `StepPatternCompiler`'s own
   compile path (only the `Generation` namespace reads it), so this is
   safe to change with no effect on step-matching/compiling. Fix:
   `BuiltInParameterType` takes `useForSnippets` as a constructor
   argument instead of hardcoding `true`; the registry constructs
   `{word}` with `false` and the other three (`int`, `float`, `string`)
   with `true`. The shared-instance goal above still holds - it's the
   same one registry, just with this field no longer a dead constant.
2. `new CucumberExpressionGenerator(StepPatternCompiler.Registry).GenerateExpressions(stepText)[0]`
   - first candidate only (Goals/Non-goals). Verified against the real
   DLL: when a token could be either `{int}` or `{float}` (e.g. a bare
   `5`), the generator returns both combinations, and index `[0]` is
   reliably the most-specific one (`{int}` preferred over `{float}`
   wherever a token allows it) - confirmed with `"the player has 5 gold
   and 3 gems"` (4 candidates; `[0]` is the all-`{int}` one) and the
   worked example below.
3. `GetSource()` → the attribute's pattern argument. For step text with
   no placeholder-worthy token at all (e.g. `"a sphere is in the
   scene"`), this is just the original text unchanged, and
   `GetParameterTypes()`/`GetParameterNames()` are both empty - the
   generated stub has no parameters, same as a real hand-written
   zero-argument step.
4. `GetParameterTypes()` (mapped to C# `Type`s already) + `GetParameterNames()`
   → the method's parameter list, in order. Verified against the real
   DLL: suggested names are generic and type-based (`int1`, `float1`,
   `string1`, ...), *not* inferred from surrounding words - Cucumber's
   own generator works this way too. Corrected from an earlier draft of
   this doc, which wrongly assumed names like `degrees`/`seconds`.
5. Method name: take `GetSource()`, strip every `{...}` placeholder
   token entirely (not replaced with anything), split what's left on
   non-alphanumeric runs, capitalize each token's first letter and
   lowercase the rest, concatenate, prefix with `keyword`. This
   reproduces this codebase's own existing hand-written convention
   exactly - e.g. `"the sphere rotates to {int} degrees over {float}
   seconds"` → strip placeholders → `"the sphere rotates to degrees over
   seconds"` → `"ThenTheSphereRotatesToDegreesOverSeconds"`, matching
   `Samples~/SphereDemo/Steps/SphereDemoSteps.cs` verbatim (the method
   name derives from the literal words in the expression, independent
   of the generic parameter names from step 4). If every token was a
   placeholder (nothing left to sanitize, e.g. step text `"42"` on its
   own → source `"{int}"` → strips to `""`), fall back to `{keyword}Step`.
6. Returns a multi-line stub. Verified worked example, exactly as the
   real generator produces it for `"the sphere rotates to 45 degrees
   over 1.5 seconds"`:
   ```
   [Then("the sphere rotates to {int} degrees over {float} seconds")]
   public void ThenTheSphereRotatesToDegreesOverSeconds(int int1, double float1)
   {
       throw new NotImplementedException();
   }
   ```

### Where it hooks in

`PickleMissingStepException` gains a mutable `Snippet` property and
overrides `Message` (already `virtual` on `Exception`) to append it when
set - no new exception type, and the *same* exception instance that's
later rethrown via `ExceptionDispatchInfo.Capture(failure).Throw()`
carries the decorated text, so the Test Runner's own failure output and
`PickleStepResult.Message` (both read `Exception.Message`) pick it up
for free with no separate plumbing.

Two call sites set it, each with the keyword/text pairing that's
actually correct for what it just asked `Match` to find:

- `ScenarioRunner.cs`'s existing catch (~line 199): `step.Keyword`
  (now resolved) + `step.Text` - the normal path.
- `EventuallySteps.Eventually` (`EventuallySteps.cs:42`): currently lets
  `PickleMissingStepException` propagate uncaught, and always builds its
  inner `ArgumentExtractor` call with a hardcoded `"Then"` keyword
  (`EventuallySteps.cs:43`). Wrap that `Match` call in a catch that sets
  `Snippet` using that same hardcoded `"Then"` + `innerStepText`, then
  rethrows. Without this, `ScenarioRunner`'s catch would decorate using
  the *outer* `"eventually ... within ... seconds"` step's text instead
  of the actually-missing inner step - a wrong, misleading snippet. This
  is slightly more than the card's original example asked for; flagging
  it here rather than silently skipping the `Eventually` case.

## What's left to the builder

- Exact stub formatting details (indentation style, blank lines,
  `using System;` mention or not) - match whatever reads best next to
  the existing exception message.
- Non-letter/digit Unicode step text edge cases in the method-name
  sanitizer (beyond the ASCII cases this spec's examples cover).
- Exact wording of the catch-block changes in `EventuallySteps.cs` and
  `ScenarioRunner.cs` (comments, variable names).
