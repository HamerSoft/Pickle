# 0014. Tag-scoped BeforeScenario/AfterScenario hooks

**Status:** Accepted
**Date:** 2026-11-17

## Context

`[BeforeScenario]`/`[AfterScenario]` took no arguments, so every hook method ran for every
scenario. A suite that wants a hook for only a subset of scenarios - e.g. starting a browser
before `@ui` scenarios, or seeding data before `@needs-data` ones - had to hand-roll the check
inside the hook body by reading `TestContext.CurrentContext.Test.Properties`. That works, but it
is not what a `[BeforeScenario("ui")]`-style attribute would suggest.

The change needed more than an attribute argument. `ScenarioRunner.Run` never read scenario
tags. `PickleScenarioCase.Tags` held only a Scenario Outline row's own Examples-block tags, not
the feature + scenario + case union that `GherkinSuiteAttribute.BuildFeatureSuite` computed
separately for NUnit's `Category` property. `HookRegistry.RunBeforeScenario`/`RunAfterScenario`
took a `ScenarioContainer`, so they had no tags to filter on.

## Decision

Hook attributes take an optional tag list: `[BeforeScenario(params string[] tags)]`, with the
same shape on `[AfterScenario]`.

- A tag is accepted with or without a leading `@`, and is stripped the same way feature and
  scenario tags are.
- Multiple tags have OR semantics: `[BeforeScenario("ui", "smoke")]` runs for a scenario that
  carries either.
- Matching is an exact, case-sensitive comparison against the scenario's tag set.
- An untagged `[BeforeScenario]`/`[AfterScenario]` runs for every scenario, as before.
- Boolean tag expressions (`@a and @b`, `not @c`) are out of scope. OR over a tag list covers the
  motivating cases without a parser; AND/NOT can be added later as a separate overload.

The scenario's tag set is `PickleScenarioCase.Tags`, which now carries the full union of feature,
scenario, and Examples-row tags for every case, not only the row's own tags. It is computed once
in `ScenarioStepListBuilder.Build` and passed through the existing `PickleScenarioCase` flow, so
no new parameter is threaded through the execution layers. `HookRegistry`'s before/after methods
take the tags as a parameter. The internal overloads used by `ScenarioRunner` make that parameter
required, so a call site cannot omit it silently.

## Consequences

- Existing hooks are unaffected. Untagged hooks keep running unconditionally, and the change is
  source-compatible: existing calls to the public `BeforeScenarioAttribute`/`AfterScenarioAttribute`
  constructors and to `RunBeforeScenario(container)`/`RunAfterScenario(container)` still compile
  unchanged, because the new tag parameters are `params string[]` or optional. It is not binary-compatible
  - these are still new signatures (a `params string[] tags` constructor parameter, a new optional
  `scenarioTags` parameter), so a precompiled consumer DLL built against the old package would hit
  missing-member failures until it is recompiled.
- `PickleScenarioCase.Tags` changes meaning from "this row's Examples tags" to "every tag this
  case carries." Code that read it expecting only the row tags will see the wider set.
- A hook can be limited to matching scenarios without hand-rolled `TestContext` checks inside the
  hook body.
- A tagged hook never runs for a scenario that carries none of its tags, so a typo in a tag name
  disables the hook silently. The tag is not validated against any known set.

## References

- `docs/superpowers/specs/2026-11-17-tag-scoped-hooks-design.md`
- Board card: `Pickle/boards/backlog/in-progress/tag-scoped-hooks.md`
- `Editor/Execution/HookRegistry.cs`, `Editor/Execution/ScenarioStepListBuilder.cs`
  (`PickleScenarioCase.Tags`), `Editor/Execution/GherkinSuiteAttribute.cs`.
