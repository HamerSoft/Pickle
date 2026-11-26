---
title: Report pending skipped and undefined step statuses
reporter: Ruben Hamers
labels:
    - group-5-reporting-and-execution-visibility
priority: low
---

## Behaviour

**Checked directly against the current code:** `PickleStepResult` only tracks pass or fail
(`Passed`). Cucumber tracks five step statuses - passed, failed, skipped, pending, and undefined.
Today, a step after a failed step in the same scenario isn't marked "skipped" in
`pickle-report.txt`, and an undefined (unbound) step isn't distinguished in the report from a
step that threw an exception (ADR 0012's "exception message as the single failure surface" makes
every failure look the same).

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does distinguishing "undefined" from "failed" in the report require a different code path than
  ADR 0012 already established, or can `MissingStepSnippetGenerator`'s output simply be tagged
  with a distinct status before it reaches the report?
