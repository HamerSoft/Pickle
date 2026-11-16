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
Executed inline (TDD, 6 tasks, each committed separately), then a final whole-branch review
(opus) with one fix pass, on this branch.

### Design discussion and choices

Three ways to close the hole were on the table: (1) a stronger comment near the abstract
`[GherkinSuite]` marker - rejected, relies on a future contributor reading the right file;
(2) a guardrail test that fails if a concrete marker ever appears in `Tests.Editor` - catches
the mistake, but only for this repo; (3) fix the scanning design itself - **chosen**, because it
closes the same hole for every Pickle consumer with their own test-only fixtures, not just this
package's own tests.

The key constraint that shaped the fix: `StepRegistry.ScanAssembly`/`HookRegistry.ScanAssembly`
are generic scanners, and their own unit tests deliberately scan the whole `Tests.Editor`
assembly to *prove scanning works*, using `FakeSteps`/`FakeHooks` as the attributed methods
they expect to find. So the fix couldn't make `ScanAssembly` itself skip those classes - that
would break the tests proving it scans correctly. The leak only matters on one path:
`PickleFeatureRun.For`, which builds the shared, cached registry real scenarios run against.
That distinction is why `PickleIgnoreAttribute` only filters the *production* path and leaves
direct scans untouched, rather than being a blanket "never scan this" switch.

`PickleDisabledAttribute` came up mid-design ("while we are at it") as a related but separate
gap: no way to take one step or hook out of service, with a documented reason, without deleting
it. Two design questions were resolved by discussion rather than being my own call:
- **Class-level only, or method-level too?** Settled on both. The objection to method-level
  alone ("disabling just the `When` of one scenario makes the test worthless anyway") only
  holds when a step class holds exactly one scenario's steps. In the more common shape - one
  step class shared across many unrelated scenarios - disabling a whole class because one of
  its twelve steps is broken would break the other eleven scenarios' tests too. Method-level
  lets one broken step be flagged without that collateral damage; class-level covers the
  one-class-per-scenario shape and whole-fixture retirement.
- **Should `PickleIgnore` also be class-only?** Confirmed yes - it exists specifically to keep
  a whole test-only fixture *type* out of the production registry, never to cherry-pick methods
  within it.

### Shipped

- **`PickleIgnoreAttribute`** (class-level): excludes a type from the shared, cached
  production registry `PickleFeatureRun.For` builds, while leaving it visible to a direct
  `StepRegistry`/`HookRegistry` `ScanAssembly`/`ScanType` call. `FakeSteps`, `DuplicateFakeSteps`,
  and `FakeHooks` are tagged with it, so a future concrete `[GherkinSuite]` marker in
  `Tests.Editor` can never pick them up through the shared registry - the actual hole this card
  was about.
- **`PickleDisabledAttribute(string reason)`** (class or method): takes a step or hook out of
  service everywhere, always, with a mandatory reason. A disabled step's pattern still
  compiles, so a step whose text would have matched it throws a new
  `PickleDisabledStepException` naming the reason instead of a bare "missing step". A disabled
  hook is just skipped. A method's own reason wins over its class's reason when both are present.

Mechanism: `AssemblyScanning.ScanAssemblyMethods` gained an optional per-type include filter
(default: include everything, so every pre-existing call site is unaffected); only
`PickleFeatureRun.For` passes one, built from `PickleIgnoreAttribute`.
`AssemblyScanning.DisabledReason(MethodInfo)` is the shared check both registries' `ScanMethod`
use for `PickleDisabledAttribute`, independent of the filter mechanism since it must apply to
every scan path, not just the production one.

### Final review and fix pass

A fresh whole-branch review (opus, read-only) found no Critical issues but four Important
ones, fixed in one follow-up pass (commit `079e5fd`):
- Ironic self-inflicted instance of the exact bug this card closes: the new test fixtures added
  for `PickleDisabled`'s own tests (`StepsWithADisabledMethod`, `HooksWithADisabledMethod`, etc.)
  had live, untagged methods that would have leaked into the shared production registry the
  same way `FakeSteps`/`FakeHooks` originally could have. Tagged them `[PickleIgnore]` too, with
  a regression test proving each is excluded from the filtered scan.
- `[PickleDisabled(null)]` silently meant "not disabled", because presence was inferred from a
  non-null reason string instead of attribute presence. Fixed so the attribute's mere presence
  always disables, reason or not.
- A Review Focus item (multiple disabled bindings matching the same step text) had no test
  backing it, even though the plan claimed it did. Added the missing test.
- One Review Focus line asserted the opposite of the implemented, intentional dedup-vs-filter
  behavior. Ruled to keep the behavior (never exercised in production, since `PickleFeatureRun.For`
  always scans into a fresh registry) and fixed the actual gap - documented the caveat on both
  registries' public `ScanAssembly`, not just the internal helper that implements it.

Several Minor findings (attribute-inheritance default inconsistency, a stale XML doc comment,
a couple of misleadingly-named tests, `.meta` files landing in a later commit than their source
files) were deliberately left unfixed and ledgered rather than folded into this pass.

Verified: EditMode suite green except one pre-existing, unrelated `FeatureFileLocatorTests`
failure (`FindFeatureFilesUnder_SortsOrdinally_AndStopsAtNestedAssemblyFolders`) - already
present on this branch before this work started, not touched by it. Final full-suite tally:
164/165.

## Open Questions

Resolved: went further than a guardrail test. `PickleIgnoreAttribute` makes the leak
structurally impossible rather than just caught by a test, and applies to any Pickle
consumer's own test-only fixtures, not only this repo's. `PickleDisabledAttribute` was added
alongside it after discussion - a related but separate gap (no way to take a step/hook out of
service with a documented reason) found while designing the fix.
