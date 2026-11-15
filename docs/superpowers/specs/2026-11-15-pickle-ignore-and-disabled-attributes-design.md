---
title: PickleIgnore and PickleDisabled attributes
date: 2026-11-15
reporter: Ruben Hamers
status: design
---

# PickleIgnore and PickleDisabled attributes

## Intent and why

From `Pickle/boards/backlog/in-progress/guard-against-shared-registry-leaking-test-only-fixtures.md`:
`StepRegistry`/`HookRegistry.ScanAssembly` scan an entire assembly with no
scoping, and `PickleFeatureRun.For` caches one shared registry per assembly
for the domain's lifetime. `Tests.Editor`'s own `FakeSteps`/`FakeHooks`
(used to unit-test the registries themselves) carry real `[Given]`/
`[BeforeScenario]` attributes. Today this is harmless only because
`Tests.Editor`'s `[GherkinSuite]` marker is deliberately `abstract`, so NUnit
never builds real suites from it. The moment a future contributor adds a
concrete `[GherkinSuite]` marker to that assembly, the shared cache would
scan `FakeSteps`/`FakeHooks` in too, silently polluting every real
scenario's step/hook matching for the rest of the domain's lifetime.

While designing the fix, a second, related gap came up: there is no way to
take a step or hook definition out of service (e.g. while its implementation
is broken or its behavior is under rework) without deleting it or getting a
bare "missing step" error that gives no hint why.

This spec covers two small, additive attributes that close both gaps.

## Goals

- A real `[GherkinSuite]` marker added anywhere in `Tests.Editor` must never
  be able to pick up `FakeSteps`/`FakeHooks` (or any future such fixture)
  through `PickleFeatureRun`'s shared registry.
- The fix must be general: any Pickle consumer with their own test-only/demo
  step or hook classes gets the same guarantee, not just this repository.
- The registries' own unit tests (which deliberately scan `Tests.Editor` via
  `StepRegistry.ScanAssembly`/`HookRegistry.ScanAssembly` to prove scanning
  works) must keep working unmodified.
- A step or hook method/class can be taken out of service with a mandatory,
  surfaced reason, without deleting it.

## Non-goals

- No change to the zero-config scanning model for ordinary step/hook classes.
- No Gherkin-tag-based disabling (e.g. `@disabled` in a `.feature` file) -
  out of scope for this spec.
- No change to how ambiguous *live* step matches are reported.

## Approaches considered

1. **Comment only** on the existing abstract marker. Costs nothing but relies
   on a future contributor reading it; rejected as not an actual guard.
2. **A guardrail test** that fails if a concrete `[GherkinSuite]` marker ever
   appears in `Tests.Editor`. Catches the mistake but only documents the
   trap for this repo; does nothing for other Pickle consumers with the same
   shape of problem.
3. **Fix the scanning design itself** - chosen. Scope *what* the production
   registry path sees without touching the registries' own generic,
   already-tested scanning behavior.

## Decisions

### `PickleIgnoreAttribute`

- `[AttributeUsage(AttributeTargets.Class)]`, no members, lives in
  `HamerSoft.Pickle.Editor.Discovery`.
- Excludes the type from the registry `PickleFeatureRun.For` builds and
  caches for real scenario runs.
- Does **not** exclude the type from a direct `ScanAssembly`/`ScanType` call
  - those stay exactly as generic as they are today, so
  `StepRegistryTests`/`HookRegistryTests` keep passing unmodified.
- `FakeSteps`, `DuplicateFakeSteps` (`StepRegistryTests.cs`) and `FakeHooks`
  (`HookRegistryTests.cs`) get tagged with it - this is what actually closes
  the card's hole.

Mechanism: `AssemblyScanning.ScanAssemblyMethods` gains an optional
`Func<Type, bool> includeType` parameter (default `null` = include
everything, so every existing call site is unaffected). `StepRegistry` and
`HookRegistry`'s `ScanAssembly` forward an optional filter of the same
shape. `PickleFeatureRun.For` is the only call site that passes one, built
from `PickleIgnoreAttribute`.

### `PickleDisabledAttribute`

- `[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]`,
  constructor `PickleDisabledAttribute(string reason)`, exposes `Reason`,
  lives in `HamerSoft.Pickle.Editor.Discovery`.
- Unlike `PickleIgnore`, this makes a step or hook unavailable *everywhere,
  always* - including direct scans. There is no "but the framework's own
  tests need to see it" exception here.
- Class-level and method-level are both supported: a step class is often
  shared by many unrelated scenarios, so disabling one broken method must
  not take the rest of that class's steps down too. A class-level use
  disables every attributed method on that type in one go, for the case
  where a whole fixture is out of service. If both are present on one
  method (method attribute plus a class-level one), the method-level reason
  wins for that method.
- On a step method (`[Given]`/`[When]`/`[Then]`): the pattern still compiles
  normally (so it can still recognize step text) but the binding is kept
  out of `StepRegistry.Bindings`/matching. If no *live* binding matches a
  step's text but a disabled one does, `Match` throws a new
  `PickleDisabledStepException` naming the method and its reason, instead
  of the generic `PickleMissingStepException`. A malformed pattern on a
  disabled step is still reported through `InvalidDefinitions` exactly as
  for a live step - disabling a step must never hide a broken pattern.
- On a hook method (`[BeforeScenario]`/`[AfterScenario]`): simply excluded
  from `HookRegistry`'s hook lists at scan time. Hooks aren't matched by
  text, so there is nothing to surface a reason against.

## What's left to the builder

- Exact wording of `PickleDisabledStepException`'s message when more than
  one disabled binding matches the same step text (e.g. a short list like
  the existing `PickleAmbiguousStepException`'s).
- Exact XML doc wording on both new attributes and the new exception type.
