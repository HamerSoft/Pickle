---
title: Add BeforeTestRun and AfterTestRun hooks
reporter: Ruben Hamers
priority: low
labels:
    - group-4-hook-system
links:
    - type: relates-to
      card: support-tag-expressions-for-hooks-and-filters
---

## Behaviour

**Checked directly against the current code:** Pickle has Before/After hooks scoped to a step
(ADR 0016), a scenario, and a feature (ADR 0017), but nothing scoped to the whole test run -
there's no equivalent of Cucumber's `BeforeAll`/`AfterAll` or Reqnroll's `[BeforeTestRun]`/
`[AfterTestRun]` for one-time setup/teardown across an entire suite execution.

NUnit's own `[SetUpFixture]` may already cover this as a workaround (it runs once per assembly/
namespace around all tests in scope) - this hasn't been verified against how Pickle's
dynamically-built `TestMethod`s interact with it.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does `[SetUpFixture]` already solve this well enough that a dedicated Pickle hook attribute
  isn't needed, or does Pickle's own hook/DI model (ADR 0005) need a first-class run-scoped tier
  to fit naturally alongside the existing step/scenario/feature tiers?
