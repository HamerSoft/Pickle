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

## Details

Brainstormed with Ruben and written up as a short design:
`docs/superpowers/specs/2026-11-15-pickle-ignore-and-disabled-attributes-design.md`, then an
implementation plan: `docs/superpowers/plans/2026-11-15-pickle-ignore-and-disabled-attributes.md`.
Executed inline (TDD, 6 tasks, each committed separately) on this branch.

Shipped two new attributes rather than a guardrail test, closing the hole for every Pickle
consumer, not just this repo:

- **`PickleIgnoreAttribute`** (class-level): excludes a type from the shared, cached
  production registry `PickleFeatureRun.For` builds, while leaving it visible to a direct
  `StepRegistry`/`HookRegistry` `ScanAssembly`/`ScanType` call - so the registries' own unit
  tests (which deliberately scan the whole `Tests.Editor` assembly to prove scanning works)
  keep working unmodified. `FakeSteps`, `DuplicateFakeSteps`, and `FakeHooks` are now tagged
  with it, so a future concrete `[GherkinSuite]` marker in `Tests.Editor` can never pick them
  up through the shared registry - the actual hole this card was about.
- **`PickleDisabledAttribute(string reason)`** (class or method): takes a step or hook out of
  service everywhere, always, with a mandatory reason. A disabled step's pattern still
  compiles, so a step whose text would have matched it throws a new
  `PickleDisabledStepException` naming the reason instead of a bare "missing step". A disabled
  hook is just skipped. Class-level disables every attributed method on that type at once (for
  a whole retired fixture); method-level lets one broken step in an otherwise-shared step class
  be turned off without taking its unrelated siblings down too. A method's own reason wins over
  its class's.

Mechanism: `AssemblyScanning.ScanAssemblyMethods` gained an optional per-type include filter
(default: include everything, so every pre-existing call site is unaffected); only
`PickleFeatureRun.For` passes one, built from `PickleIgnoreAttribute`.
`AssemblyScanning.DisabledReason(MethodInfo)` is the shared check both registries' `ScanMethod`
use for `PickleDisabledAttribute`, independent of the filter mechanism since it must apply to
every scan path, not just the production one.

Verified: EditMode suite green except one pre-existing, unrelated `FeatureFileLocatorTests`
failure (`FindFeatureFilesUnder_SortsOrdinally_AndStopsAtNestedAssemblyFolders`) - already
present on this branch before this work started, not touched by it.

## Open Questions

Resolved: went further than a guardrail test. `PickleIgnoreAttribute` makes the leak
structurally impossible rather than just caught by a test, and applies to any Pickle
consumer's own test-only fixtures, not only this repo's. `PickleDisabledAttribute` was added
alongside it after discussion - a related but separate gap (no way to take a step/hook out of
service with a documented reason) found while designing the fix.
