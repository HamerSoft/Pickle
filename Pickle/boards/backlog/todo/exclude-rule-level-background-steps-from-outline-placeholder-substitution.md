---
title: Exclude Rule-level Background steps from Outline placeholder substitution
reporter: Ruben Hamers
priority: low
links:
    - type: relates-to
      card: substitute-scenario-outline-placeholders-into-tables-and-doc-strings
---

## Behaviour

Rule-level Background steps still receive Scenario Outline placeholder substitution. ADR 0006
flattens a `Rule`'s own Background into `scenario.Steps` during parsing (`GherkinDocumentLoader.MapScenario`),
so by the time `ScenarioStepListBuilder.Build` runs those steps are indistinguishable from the
scenario's own steps and `Substitute` treats them like any other step. Task 4 of
`substitute-scenario-outline-placeholders-into-tables-and-doc-strings` only excluded the separable
Feature-level Background case, so a Rule's Background containing a `<...>` token is still altered
by whatever Examples columns the following outline defines.

Fixing this needs new public-model surface: `PickleScenario` would have to expose where the
Rule-level Background ends (e.g. a boundary or count), so `Build` can split the list the same way
it does for the Feature-level case. That runs against ADR 0006's stated goal of keeping
Rule-awareness out of everything downstream of parsing, so it needs its own design discussion
rather than being bundled into the Feature-level fix.

See `docs/superpowers/specs/2026-11-24-scenario-outline-placeholder-substitution-design.md`
(Non-goals, and Decision 4 "Rule-level Background: deferred, not silently dropped") and ADR 0006
(`docs/adr/0006-flatten-the-document-model.md`).

## Open Questions

- Is a boundary count on `PickleScenario` acceptable given ADR 0006, or is there a way to mark
  Rule-originated steps without adding Rule-aware state to the model?
- Should Rule-level Background steps be excluded from substitution to match upstream Cucumber
  (which never substitutes outline placeholders into Background steps), and does that change
  need a companion ADR amendment?
