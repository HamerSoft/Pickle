---
title: Support tag expressions for hooks and filters
reporter: Ruben Hamers
labels:
    - group-4-hook-system
priority: medium
links:
    - type: relates-to
      card: expose-tag-expressions-in-the-feature-file-browser-test-runner-ui
---

## Behaviour

**Checked directly against the current code:** tag-scoped hooks (ADR 0014) match an OR-list of
exact, case-sensitive tags - a hook fires if the scenario has *any* of the listed tags. Cucumber's
tag expressions support full boolean combinators: `@a and @b`, `@a or @b`, `not @c`, and
parenthesised groups. Reqnroll is also OR-only for scoped bindings, so this gap is specifically
against Cucumber proper, not against the .NET ecosystem's own conventions.

Tag-based test filtering has the same limitation: tags become NUnit categories
(`GherkinSuiteAttribute`), so Unity's own category filter works, but there's no way to express
"tagged `@smoke` but not `@slow`" as a single filter the way a Cucumber tag expression would.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Is a small tag-expression parser (and/or/not/parens) worth adding given Reqnroll - the closer
  .NET comparison - doesn't have it either, or does NUnit's own category filter already cover
  enough real use cases to deprioritize this?
