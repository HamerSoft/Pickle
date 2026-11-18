---
title: Feature-scoped hooks and a feature-level dependency injection tier
reporter: Ruben Hamers
priority: medium
links:
    - type: relates-to
      card: tag-scoped-hooks
---

## Behaviour

**Checked directly against the current code:** `ScenarioContainer` is created fresh per scenario in
`PickleScenarioTestMethods.RunPickleScenario` (`Editor/Execution/GherkinSuiteAttribute.cs`:
`var container = new ScenarioContainer();`) - deliberately scoped to one scenario, per ADR 0005
("Scenario-scoped DI instead of global/static step state"). There is no longer-lived container tied to a
feature file; every scenario in a feature, even ten scenarios in the same `.feature`, gets a brand new,
empty container.

Reqnroll's `FeatureContext` + `[BeforeFeature]`/`[AfterFeature]` hooks give setup/teardown and shared
state that lives once per feature file, across every scenario in it, rather than being reset between
them. Concrete case this is missing today: a feature with ten scenarios that all need the same (slow)
scene load - today that scene load re-runs in every scenario's `[BeforeScenario]` hook, since nothing
longer-lived than a scenario exists to cache it in.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-17) - ranked as the most
architecturally significant of the top crucial gaps: this is a genuinely new, longer-lived container
tier parallel to the existing scenario-scoped one (created once per feature in
`GherkinSuiteAttribute.BuildFeatureSuite`, which already has the `PickleFeature` in scope), not a small
extension of what exists today.

## Open Questions

- Does `[AfterFeature]` reliably run even if a scenario mid-feature throws or is abandoned, mirroring the
  existing abandoned-scenario cleanup machinery (`ScenarioRunner`'s pending-cleanup mechanism) that
  already guarantees `[AfterScenario]` runs in that case? What does "after the whole feature" even mean
  if NUnit runs the feature's scenarios across multiple frames/test-runner invocations, or a future
  parallel runner interleaves them?
- Resolution model: does a step/hook class ask for feature-scoped state transparently (constructor
  injection that checks the feature tier if the scenario tier doesn't have it), or does it have to
  explicitly request something like a `FeatureContext` parameter, the way Reqnroll does?
- Lifetime/identity: is the feature-scoped container keyed by the `.feature` file, by the generated NUnit
  suite, or something else - and does `PickleFeatureRun`'s existing per-test-assembly caching
  (`PickleFeatureRun.Cache`, keyed by assembly) need a second cache tier keyed by feature, with its own
  domain-reload-clearing concerns (ADR 0001)?
- Does NUnit guarantee scenario execution order within one generated suite closely enough to rely on
  "all scenarios in this feature definitely ran between `BeforeFeature` and `AfterFeature`," or does this
  need its own explicit tracking (e.g. counting scenarios started/finished) independent of NUnit's own
  ordering?
