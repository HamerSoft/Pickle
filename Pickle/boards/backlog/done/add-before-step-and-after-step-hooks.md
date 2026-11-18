---
title: Add BeforeStep/AfterStep hooks
reporter: Ruben Hamers
priority: medium
links:
    - type: relates-to
      card: tag-scoped-hooks
---

## Behaviour

**Checked directly against the current code:** `HookRegistry` (`Editor/Execution/HookRegistry.cs`) only
knows `[BeforeScenario]`/`[AfterScenario]` (now tag-scoped - see the related card). `ScenarioRunner.Run`
(`Editor/Execution/ScenarioRunner.cs`) calls `hooks.RunBeforeScenario` once before the step loop starts
and `hooks.RunAfterScenario` once after it ends; the `foreach (var step in scenarioCase.Steps)` loop in
between has no hook point of any kind around an individual step.

Cucumber (Cucumber-JS's `Before`/`After` with a step-scoped variant) and Reqnroll (`[BeforeStep]`/
`[AfterStep]`) both support hooks that run around *every individual step*, not just once per scenario.
Concrete case this is missing today: a team debugging an intermittent UI scenario wants to screenshot or
log timing after *every* step to narrow down where things go wrong - today that means duplicating logging
code into every step method, since nothing runs generically around each step.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-17) - ranked as one of the
top crucial gaps, with small-to-moderate architecture impact: `HookRegistry` already has the
attribute-scan pattern this would reuse; the only new work is the attributes themselves and new call
sites inside `ScenarioRunner.Run`'s existing per-step loop (which already has access to each `step`'s text
and pass/fail outcome).

## Open Questions

- Tag-scoped the same OR-over-a-tag-list way `[BeforeScenario]`/`[AfterScenario]` are (see the related
  card), scoped to the *scenario's* tags, or could a step-level hook ever need its own, separate
  targeting (e.g. "only around a step whose text matches X")? Scenario-tag scoping, matching the existing
  precedent, seems like the obvious first cut.
- Does the hook method get the step's text and/or its pass/fail outcome as parameters (useful for
  "log every step" use cases), or does it run generically with no step-specific context, the same way
  `[BeforeScenario]`/`[AfterScenario]` take no step-specific arguments today?
- Failure semantics: does a `BeforeStep` failure behave like a `BeforeScenario` failure (skip just that
  step, continue to `AfterScenario`), or does it fail the whole scenario outright? Does an `AfterStep`
  failure on a step that itself passed turn the scenario result into a failure, the same way a failing
  `AfterScenario` hook already can?
- Does a `BeforeStep`/`AfterStep` failure on an abandoned/disposed scenario (the existing
  abandoned-scenario cleanup path in `ScenarioRunner`) need any special handling, or does it fall out of
  the existing per-step try/catch for free?
