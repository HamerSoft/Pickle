---
title: Substitute Scenario Outline placeholders into the scenario name
reporter: Ruben Hamers
priority: low
links:
    - type: relates-to
      card: substitute-scenario-outline-placeholders-into-tables-and-doc-strings
---

## Behaviour

**Checked directly against the current code:** `ScenarioStepListBuilder.BuildName` builds each
outline example's display name as `"Title (col: val, ...)"` but never replaces a `<col>` token
that appears literally inside the outline's own title. For `Scenario Outline: Eat <n> coins`, the
Test Runner shows the literal text `Eat <n> coins (n: 3)` instead of the resolved `Eat 3 coins`.

The upstream `pickles` compiler replaces placeholders in the scenario name as part of compiling
each example row. The name stays unique either way (the `(col: val)` suffix already guarantees
that), so this is cosmetic rather than a correctness bug - but it's a visible mismatch with how
every other Cucumber implementation names outline examples.

Found while comparing Pickle against the Gherkin spec and Cucumber/Reqnroll (gap analysis,
2026-11-24).

## Open Questions

- Should the `(col: val, ...)` suffix be kept once the name itself has the resolved values
  substituted in, or does keeping both become redundant/noisy?
