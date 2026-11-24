---
title: Add more built-in Cucumber Expression parameter types
reporter: Ruben Hamers
labels:
    - group-2-parameter-types-and-table-conversion
priority: low
links:
    - type: relates-to
      card: add-the-anonymous-parameter-type
---

## Behaviour

**Checked directly against the current code:** `StepPatternCompiler`'s built-in registry only
defines `{int}`, `{float}` (returned as `double`), `{word}`, and `{string}`. Cucumber-JVM's
built-ins additionally include `{long}`, `{double}`, `{byte}`, `{short}`, `{bigdecimal}`, and
`{biginteger}`. (`{}`, the anonymous type, is tracked separately as
`add-the-anonymous-parameter-type` since it's the highest-value one missing.)

Lower priority than the anonymous type - a project needing, say, a `long` argument today can
still use `{int}` (if it fits) or a custom parameter type (ADR 0015).

Found while comparing Pickle against Cucumber-JVM (gap analysis, 2026-11-24).

## Open Questions

- Which of the JVM-only numeric types are actually worth adding for a Unity/C# audience - `long`
  and `double`-as-distinct-from-`float` seem most likely to come up; `bigdecimal`/`biginteger`
  have no obvious .NET equivalent worth matching.
