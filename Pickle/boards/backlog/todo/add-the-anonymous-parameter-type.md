---
title: Add the anonymous parameter type
reporter: Ruben Hamers
labels:
    - group-2-parameter-types-and-table-conversion
priority: low
---

## Behaviour

**Checked directly against the current code:** `StepPatternCompiler`'s built-in parameter-type
registry only defines `{int}`, `{float}`, `{word}`, and `{string}`. Cucumber Expressions'
standard built-ins also include `{}` - the anonymous type, which matches any value with no type
conversion (equivalent to a plain regex capture group). Using `{}` in a step pattern today most
likely throws `UndefinedParameterTypeException` (not covered by any existing test).

This is the single most useful missing built-in parameter type - it's the standard "I don't care
what this is, give me the raw text" escape hatch in every other Cucumber Expressions
implementation.

Found while comparing Pickle against the Gherkin spec and Cucumber/Reqnroll (gap analysis,
2026-11-24).

## Open Questions

- Should `{}` resolve to `string` (consistent with `{string}` but without requiring quotes), or
  to `object`?
