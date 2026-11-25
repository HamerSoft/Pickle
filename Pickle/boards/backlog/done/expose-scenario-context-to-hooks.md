---
title: Expose scenario context to hooks
reporter: Ruben Hamers
labels:
    - group-4-hook-system
priority: medium
links:
    - type: relates-to
      card: support-tag-expressions-for-hooks-and-filters
---

## Behaviour

**Checked directly against the current code:** hooks only see the *current step* and its result
through `IStepContext` (ADR 0016) - there's no object exposing the scenario's own name, tags, or
pass/fail status. Cucumber exposes a `Scenario` object to hooks; Reqnroll has `ScenarioContext`
and `FeatureContext` for exactly this.

Practically, an `[AfterScenario]` hook can't today write "scenario X failed" to a log, decide to
take a screenshot only on failure, or branch behaviour based on the scenario's tags - all common
things to want in an AfterScenario hook specifically.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does this need a new `IScenarioContext` (name, tags, current status) injected alongside
  `IStepContext`, available to `[BeforeScenario]`/`[AfterScenario]` hooks specifically, or should
  it be the same context object used for feature-level hooks (ADR 0017)'s `FeatureContainer`?
- Related to `support-attachments-in-failure-reports` - a scenario-status-aware hook is the
  natural place to decide whether to capture an attachment.
