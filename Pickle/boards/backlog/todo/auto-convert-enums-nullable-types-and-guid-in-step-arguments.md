---
title: Auto-convert enums nullable types and Guid in step arguments
reporter: Ruben Hamers
priority: medium
labels:
    - group-2-parameter-types-and-table-conversion
---

## Behaviour

**Checked directly against the current code:** `ArgumentExtractor` and `DataTableConverter` both
convert matched text into a step's parameter type via a plain `Convert.ChangeType`. That throws
for `enum` targets and for `Nullable<T>` targets - it doesn't know how to do either conversion.
The only workaround today is writing a custom parameter type (ADR 0015) for every enum a project
wants to accept as a step argument.

Enum arguments are common in game step definitions (`Given the door is <State>` where `State` is
`Open|Closed|Locked`), so this is a real everyday friction point, not a theoretical gap.
Cucumber-JVM's object mapper and Reqnroll both convert enums automatically out of the box.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24). Flagged as
cheap to fix and high value - a few extra `Convert`-path branches (or `Enum.Parse`/
`Nullable.GetUnderlyingType` checks) before falling back to `Convert.ChangeType`.

## Open Questions

- Should enum matching be case-insensitive by default (reducing friction for Gherkin's usually
  Title-Case step text), and does a bad enum value need a clearer error than `Convert.ChangeType`
  gives today?
- Does `Guid.Parse` need its own explicit branch, or does `TypeDescriptor.GetConverter` cover
  `Guid`, `Nullable<T>`, and enums all together with one general-purpose fallback?
