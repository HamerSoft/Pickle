---
title: Suggest a step-definition snippet for a missing step
reporter: Ruben Hamers
priority: medium
---

## Behaviour

`PickleMissingStepException` (`Editor/Discovery/StepRegistry.cs`) just echoes the step's raw
text back:

```csharp
public PickleMissingStepException(string stepText)
    : base($"No step definition matches step text: \"{stepText}\"") { }
```

Every mainstream Cucumber implementation (Cucumber-JVM, SpecFlow, behave, cucumber-js) prints a
ready-to-paste method stub for an undefined step - the right attribute, a method name derived
from the text, and placeholder parameters for anything that looks like a number or quoted
string. For a BDD tool whose whole pitch is fast onboarding, this is probably the single
biggest first-five-minutes friction point: today, getting from "wrote a Gherkin step" to "have
a compiling step method" is entirely manual.

A snippet needs:
- The right keyword attribute (`[Given]`/`[When]`/`[Then]`) - the step's keyword is already
  known at the point `PickleMissingStepException` would be raised (it's on `PickleStep`).
- A Cucumber Expression (or regex) derived from the step text, with numeric tokens replaced by
  `{int}`/`{float}` and quoted-string tokens by `{string}` - mirroring the parameter types
  `ArgumentExtractor`/`StepPatternCompiler` already know how to bind.
- A method signature with one parameter per placeholder, typed to match.
- A method name derived from the step text (e.g. `"the player has {int} gold"` ->
  `ThePlayerHasGold(int gold)` or similar).

## Progress

**2026-11-17:** **Fixed** on branch `feature/missing-step-snippet`
([PR #10](https://github.com/HamerSoft/Pickle/pull/10)). `PickleMissingStepException` gained
a mutable `Snippet` property and an overridden `Message` so the same exception instance
carries the snippet through to both surfaces with no separate plumbing. A new
`MissingStepSnippetGenerator` (`Editor/Discovery/`) wraps the vendored
`CucumberExpressions.dll`'s own official snippet generator (`CucumberExpressionGenerator`) -
already shipped for matching/compiling, previously unused for generation - rather than a
hand-rolled heuristic. `And`/`But` steps are resolved to their real preceding
`Given`/`When`/`Then` in `ScenarioStepListBuilder` before a snippet is built, since there's no
`[And]`/`[But]` attribute. Full design/decision record:
`docs/superpowers/specs/2026-11-17-missing-step-snippet-design.md` and
`docs/superpowers/plans/2026-11-17-missing-step-snippet.md`. Verified on both
Unity `2022.3.16f1` (Mono: 185/185 EditMode, 6/6 PlayMode) and `7000.0.0a12` (CoreCLR:
187/187 EditMode - two more tests are `UNITY_7000_0_OR_NEWER`-gated and don't compile
under Mono - 6/6 PlayMode), plus a fresh whole-branch review (opus) with no Critical
findings.

Not included - the generator never adds a trailing `PickleDataTable`/doc-string parameter
for a missing step that carries one (`ArgumentExtractor` supports it, but it's outside what
this card's own worked examples ever needed); left as a possible small follow-up.

## Open Questions

- ~~Where should the snippet be surfaced...~~ The exception's own `Message`, since
  `ScenarioRunner`'s report path and the Test Runner's own failure output both already read
  `Exception.Message` - no separate plumbing needed for either.
- ~~Should the generated expression use Cucumber Expressions or raw regex?~~ Cucumber
  Expressions, via the vendored library's own generator - see above.
- ~~How aggressive should the number/quoted-string detection be?~~ Exactly as aggressive as
  the vendored generator already is (delegated entirely, not re-implemented) - its behavior
  mirrors Cucumber-JVM/behave's own snippet output.
