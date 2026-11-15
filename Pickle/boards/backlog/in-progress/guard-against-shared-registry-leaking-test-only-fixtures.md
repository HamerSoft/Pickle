---
title: Guard against shared registry leaking test-only fixtures
reporter: Ruben Hamers
priority: low
---

## Behaviour

From the /code-review pass (finding, downgraded to PLAUSIBLE/latent after verification).
`StepRegistry`/`HookRegistry.ScanAssembly` scan the whole test assembly with no suite
scoping, and `PickleFeatureRun.For` caches one shared registry per assembly for the whole
domain lifetime. Test-only helper classes with real `[Given]`/`[BeforeScenario]` attributes
(`FakeSteps`, `FakeHooks` in the unit tests) would bleed into every real `[GherkinSuite]`
scenario sharing that assembly's cache.

Checked directly: `Tests.Editor`'s own `[GherkinSuite]` marker is deliberately `abstract`
(comment at `GherkinSuiteAttributeTests.cs:15` - NUnit skips abstract classes during real
discovery), so this doesn't fire today. It's a real trap for a future contributor: adding
any concrete `[GherkinSuite]` marker to `Tests.Editor` would immediately trigger it.

## Open Questions

- Worth a guardrail (e.g. a comment, or an assertion in the abstract marker's own test) so a
  future contributor doesn't add a concrete marker there without noticing?
