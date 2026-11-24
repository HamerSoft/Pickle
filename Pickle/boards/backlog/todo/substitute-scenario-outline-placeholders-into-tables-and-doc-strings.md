---
title: Substitute Scenario Outline placeholders into tables and doc strings
reporter: Ruben Hamers
priority: high
---

## Behaviour

**Checked directly against the current code:** `ScenarioStepListBuilder.Substitute` only replaces
`<col>` placeholders inside a step's text. It passes `step.Table` and `step.DocString` through
unchanged. The Gherkin spec allows placeholders inside multiline step arguments too, and the
official `pickles` compiler replaces them in table cells, doc string content, and doc string media
type.

Today, a Scenario Outline like:

```gherkin
Scenario Outline: Seed the wallet
  Given the wallet contains
    | gold | <amount> |
  Examples:
    | amount |
    | 5      |
```

silently runs with the literal string `<amount>` in the table cell instead of `5`. This is a
correctness bug, not a missing convenience - any outline that uses a table or doc string instead
of inline step text produces wrong data without any error.

Found while comparing Pickle against the Gherkin spec and Cucumber/Reqnroll (gap analysis,
2026-11-24). Ranked highest priority of the placeholder-substitution gaps because it silently
produces wrong test data rather than failing loudly.

## Open Questions

- Does substitution need to walk `PickleDataTable` cell-by-cell and `PickleStep.DocString`
  content, or is there a single shared substitution helper that should apply to step text, table
  cells, and doc string content alike?
- Should this share an implementation with `substitute-scenario-outline-placeholders-into-the-scenario-name`
  and `leave-unmatched-scenario-outline-placeholders-as-literal-text`, since all three touch the
  same `Substitute`/`BuildName` code path?
