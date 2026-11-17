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

## Open Questions

- Where should the snippet be surfaced - appended to the exception message (shows up directly
  in the Test Runner's failure output), written to the Pickle text report, logged to the
  Console, or some combination?
- Should the generated expression use Cucumber Expressions (`{int}`, `{string}`) or raw regex?
  Cucumber Expressions match the rest of this codebase's preferred style and are easier to read
  in a generated snippet.
- How aggressive should the number/quoted-string detection be - e.g. does `"3rd"` or a hyphenated
  word risk a wrong placeholder guess that's more confusing than no guess at all?
