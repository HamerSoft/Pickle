---
title: Add a dry-run mode
reporter: Ruben Hamers
labels:
    - group-5-reporting-and-execution-visibility
priority: low
links:
    - type: depends-on
      card: report-pending-skipped-and-undefined-step-statuses
---

## Behaviour

**Checked directly against the current code:** there's no way to check that every step across a
project's `.feature` files resolves to a bound step definition without actually running the
scenarios. Cucumber's `--dry-run` does exactly this - it's a cheap CI check ("did anyone forget
to implement a step, or typo a Cucumber Expression") that needs no Play Mode and runs in seconds.

Pickle already does the equivalent matching work internally (`StepRegistry.Match`,
`MissingStepSnippetGenerator`) every time a scenario actually runs - a dry-run mode would mostly
be exposing that existing matching pass as a standalone check.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does this want to be a menu command/editor window action, a method callable from CI scripts, or
  both?
