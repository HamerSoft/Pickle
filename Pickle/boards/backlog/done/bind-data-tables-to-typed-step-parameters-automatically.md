---
title: Bind data tables to typed step parameters automatically
reporter: Ruben Hamers
labels:
    - group-2-parameter-types-and-table-conversion
priority: medium
links:
    - type: depends-on
      card: auto-convert-enums-nullable-types-and-guid-in-step-arguments
---

## Behaviour

**Checked directly against the current code:** data table conversion (ADR 0018) exists as
`ToList<T>`/`ToObject<T>` extension methods a step body calls manually on the raw
`PickleDataTable` parameter, with `[TableColumn]` for header overrides. There's no way for a step
to simply declare a typed trailing parameter (e.g. `List<Item> items`) and have Pickle bind the
table to it automatically the way Cucumber's `@DataTableType` transformers or Reqnroll's
`CreateSet<T>`-on-parameter-binding do.

This isn't a missing capability so much as a missing convenience - everything `ToList<T>`/
`ToObject<T>` do is already reachable, just one explicit method call away inside the step body
instead of being inferred from the parameter's declared type.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does automatic binding replace the existing `PickleDataTable` trailing-parameter convention
  (`ArgumentExtractor`), or does it need to coexist - i.e. bind automatically only when the
  parameter type isn't `PickleDataTable` itself?
- Does this depend on `support-registering-custom-cucumber-expression-parameter-types`'s
  conversion machinery, or is table-to-object conversion independent enough to ship on its own?
