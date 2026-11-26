---
title: Ship Unity parameter types as an importable sample, registered via ParameterTypes.Register<T>
date: 2026-11-26
reporter: Ruben Hamers
status: design
---

# Ship Unity parameter types as an importable sample, registered via `ParameterTypes.Register<T>`

## Intent and why

`docs/UNITY_PARAMETER_TYPES.md` (this card's first pass, PR #22) published ten recipes as
markdown code blocks for a consumer to retype or copy by hand. The reporter asked for real,
shipped code instead of prose, and raised a real limitation of the straightforward
"copy this `[ParameterType]` snippet into your test assembly" approach: a project with multiple
test assemblies would need to duplicate the same ten methods into every one of them, since
Pickle's scan (`GherkinSuiteAttribute.StepAssembliesFor`, confirmed directly against the code)
only ever covers exactly two assemblies per scan - the test assembly that triggered it, and
Pickle's own shared built-ins assembly. It never scans anything else, including assemblies the
test assembly references.

Checked directly against the code to find a way around that: `StepPatternCompiler`'s custom-type
registry (`_registry`, `private static readonly`) is one process-wide field, not scoped per test
assembly or per scan. `ParameterTypes.Register<T>` writes directly into it and is documented
(`ParameterTypeRegistry.cs`) as meant to be called once, before the first scenario runs - e.g.
from an `[InitializeOnLoadMethod]` - specifically for registration that "doesn't fit the scan
model." Unity guarantees `[InitializeOnLoadMethod]` methods run during Editor domain load/reload,
which always completes before NUnit's `IFixtureBuilder.BuildFrom` (what `[GherkinSuite]`
implements, and what triggers `PickleFeatureRun.For` for a given test assembly) can possibly run -
`BuildFrom` only fires once the Test Runner or `-runTests` asks NUnit to discover tests, a later,
on-demand event. So a single `[InitializeOnLoadMethod]` registration is visible to every
`[GherkinSuite]`-marked test assembly in the project, with no race and no per-assembly
duplication.

## Goals

- Ship the ten Unity-type converters as one real, compiling `.cs` file, imported once via Package
  Manager, registered via `ParameterTypes.Register<T>` from a single `[InitializeOnLoadMethod]`
  method - not copy-pasted per test assembly.
- Keep it opt-in, not a new Pickle built-in: the file must not be compiled as part of Pickle's own
  package assemblies (which would make it scan-visible to every consumer automatically with one
  fixed syntax, exactly what ADR 0021 and ADR 0035 already ruled out) - it ships under
  `Samples~/`, Unity's own mechanism for code that only compiles once a consumer explicitly
  imports it into their project.
- Update `docs/UNITY_PARAMETER_TYPES.md` to point at the sample as the primary way to get these
  recipes, and explain (briefly) how `[InitializeOnLoadMethod]` registration relates to the
  existing `[GherkinSuite]` per-test-assembly marker - that a project keeps one `[GherkinSuite]`
  per test assembly as today, and needs this sample imported exactly once, anywhere in the
  project, regardless of how many test assemblies it has.
- Register the sample in `package.json`'s `samples` array, matching the existing `SphereDemo`
  entry's shape.

## Non-goals

- No change to `StepAssembliesFor`, the scan model, or any other Pickle engine code - this is
  entirely built on the existing `ParameterTypes.Register<T>` API from ADR 0015.
- Not replacing the markdown recipes outright - they stay as the documented reference for what
  each type's literal syntax and converter actually do (and as the starting point for a project
  that wants a different syntax); the sample becomes the primary *consumption* path, not a
  replacement for the explanation.
- No new built-in parameter types - importing the sample is still an explicit, opt-in action; a
  project that never imports it is completely unaffected.

## Approaches considered

1. **`[ParameterType]`-attributed methods copied per test assembly** (the original card's
   approach, PR #22) - superseded for the "ship code" ask specifically because it doesn't scale
   past one test assembly without duplicating the same ten methods into every one.
2. **Add the converters to Pickle's own built-ins assembly** - rejected again here, same reasoning
   as ADR 0021/0035: it would force one fixed syntax on every consumer with no opt-out.
3. **`Samples~` sample containing one `[InitializeOnLoadMethod]`-registering static class** -
   chosen. Real, compiling code; imported once via Package Manager (same gesture as importing
   `SphereDemo` today); available to every test assembly in the project without scan-model
   changes or per-assembly duplication.

## What's left to the builder

- Exact namespace for the sample's static class (suggest `HamerSoft.Pickle.Samples.UnityParameterTypes`,
  matching the existing `SphereDemo` sample's own namespacing convention, confirmed by reading
  `Samples~/SphereDemo/Steps/SphereDemoSteps.cs`).
- Whether the sample needs its own `.asmdef` (check whether `SphereDemo`'s plain script content
  compiles without one, or whether `[InitializeOnLoadMethod]` in an Editor-only context requires
  one here) - `ParameterTypes.Register<T>` and `[InitializeOnLoadMethod]` are both Editor-only
  APIs, so the sample's `.cs` file needs to land somewhere Unity compiles as Editor code once
  imported; match whatever `SphereDemo` already does for its own Editor-only pieces, if any, or
  add a minimal Editor-only `.asmdef` to the sample folder if none of `SphereDemo`'s precedent
  applies.
