---
title: Support attachments in failure reports
reporter: Ruben Hamers
priority: medium
labels:
    - group-5-reporting-and-execution-visibility
links:
    - type: relates-to
      card: report-pending-skipped-and-undefined-step-statuses
    - type: depends-on
      card: expose-scenario-context-to-hooks
---

## Behaviour

**Checked directly against the current code:** `Editor/Reporting` writes a plain-text pretty
report (`Logs/pickle-report.txt`) with no mechanism for a step or hook to attach a screenshot,
text snippet, or other artifact to a scenario's result. Cucumber exposes `scenario.attach`/`log`
for exactly this; Reqnroll has `AddAttachment`/an output helper.

This is flagged as unusually high value for a game engine specifically - a screenshot captured at
the moment a scenario fails (mid-animation, wrong sprite state, UI layout issue) is often far more
useful for debugging than the exception message alone.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24). Unverified
whether NUnit's own `TestContext.AddTestAttachment` already works cleanly from inside a
dynamically-built `TestMethod` (ADR 0003) - that may be a usable foundation rather than something
Pickle needs to build from scratch.

## Open Questions

- Does `TestContext.AddTestAttachment` just work today from inside a Pickle-built test, making
  this mostly a thin convenience API (`IStepContext.Attach(...)`) over something NUnit already
  provides?
- Should this tie into `expose-scenario-context-to-hooks`, so an `[AfterScenario]` hook can decide
  to capture a screenshot only when the scenario context reports a failure?
