---
title: Support tag-scoped BeforeScenario/AfterScenario hooks
reporter: Ruben Hamers
priority: medium
---

## Behaviour

`BeforeScenarioAttribute`/`AfterScenarioAttribute` (`Editor/Execution/HookRegistry.cs`) take no
arguments:

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeScenarioAttribute : Attribute { }
```

Every hook method tagged with either attribute runs for *every* scenario, unconditionally.
Real suites commonly want a hook that only applies to scenarios carrying a particular tag -
e.g. "only spin up a browser/server before `@ui` scenarios," or "only seed test data before
`@needs-data` ones." Today that has to be hand-rolled inside the hook body (checking
`TestContext.CurrentContext.Test.Properties["Category"]` or similar), which works but isn't
what anyone reaching for `[BeforeScenario("ui")]`-style tag scoping would expect.

**Checked directly - this needs real plumbing, not just a constructor argument on the
attribute:** `ScenarioRunner.Run` never reads scenario tags at all today.
`PickleScenarioCase.Tags` (`Editor/Execution/ScenarioStepListBuilder.cs`) exists, but it only
holds a scenario *outline row's own* (Examples-block) tags - not the full union of feature-level
+ scenario-level + case-level tags that `GherkinSuiteAttribute.BuildFeatureSuite` already
computes separately (and uses only for NUnit's `Category` property, never passing it down into
execution). `HookRegistry.RunBeforeScenario`/`RunAfterScenario` take a `ScenarioContainer`, not
a scenario case or its tags, so they have no way to filter even if they wanted to.

## Progress

**2026-11-17:** **Done**, PR [#12](https://github.com/HamerSoft/Pickle/pull/12) on branch
`feat/tag-scoped-hooks`. `[BeforeScenario("ui")]`/`[AfterScenario("ui")]` now run only for a
scenario carrying `@ui` - matched against the full feature+scenario+Examples-row tag union
(`PickleScenarioCase.Tags`, widened for this), with OR semantics across multiple tags
(`[BeforeScenario("ui", "smoke")]`). An untagged hook (today's shape) keeps running for every
scenario, unconditionally - fully backward compatible.

Design doc: `docs/superpowers/specs/2026-11-17-tag-scoped-hooks-design.md`. Plan:
`docs/superpowers/plans/2026-11-17-tag-scoped-hooks.md`. ADR: `docs/adr/0014-tag-scoped-hooks.md`.

Verified on both runtimes per ADR 0001: Mono (`2022.3.16f1`, 200 EditMode + 6 PlayMode) and
CoreCLR (`7000.0.0a12`, 202 EditMode + 4 PlayMode), all green.

## Open Questions

- ~~Should the full feature+scenario+case tag union be threaded through to `ScenarioRunner.Run`
  (and from there into `HookRegistry`), or is case-level-only tagging (what
  `PickleScenarioCase.Tags` already carries) an acceptable first cut?~~ Full union - folded into
  `PickleScenarioCase.Tags` itself, computed once in `ScenarioStepListBuilder.Build`.
- ~~What should the attribute's filter syntax look like - a single tag string, `params string[]`
  (OR semantics), or something closer to Cucumber's tag expressions (`@a and @b`, `not @c`)?~~
  `params string[]`, OR semantics - covers the motivating cases without a tag-expression parser.
- ~~Should an untagged hook keep running for every scenario by default (today's behavior,
  preserved for backward compatibility), with tag-scoping only applying when the attribute is
  given one or more tags?~~ Yes - tag-scoping is opt-in, untagged hooks are unaffected.
