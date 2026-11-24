---
title: Add data table diff and assertion helpers
reporter: Ruben Hamers
priority: medium
labels:
    - group-2-parameter-types-and-table-conversion
links:
    - type: relates-to
      card: auto-convert-enums-nullable-types-and-guid-in-step-arguments
    - type: relates-to
      card: bind-data-tables-to-typed-step-parameters-automatically
---

## Behaviour

**Checked directly against the current code:** data table conversion (ADR 0018) covers turning a
table into typed objects (`ToList<T>`, `ToObject<T>`) but has no equivalent of Cucumber's
`DataTable.diff()` or Reqnroll's `CompareToSet`/`CompareToInstance` for the other common use of a
data table: asserting that an *actual* result matches an *expected* table written in the feature
file.

Today a step wanting that behaviour has to convert the table to a list and hand-write the
comparison/diff logic itself every time - this is half of what data tables are normally used for
in Cucumber-family tools (the other half, building typed input, is already covered by
`ToList<T>`/`ToObject<T>`).

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Should a mismatch produce a Cucumber-style readable diff (missing/extra/changed rows), or is a
  simpler "are these two tables equal" assertion enough for a first cut?
