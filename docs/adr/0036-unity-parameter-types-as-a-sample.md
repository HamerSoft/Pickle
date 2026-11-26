# 0036. Ship Unity parameter types as an importable sample, registered via `ParameterTypes.Register<T>`

**Status:** Superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md) (this ADR's entire premise - that these types stay opt-in via a sample - no longer holds; the sample it describes has been deleted)
**Date:** 2026-11-26

## Context

ADR 0035 published ten Unity value-type recipes as `[ParameterType]`-attributed methods in
`docs/UNITY_PARAMETER_TYPES.md`, meant to be copied by hand into a consumer's test assembly. The
reporter asked for real, shipped code instead of markdown, and raised a real limitation of the
copy-per-assembly approach: a project with multiple test assemblies would need to duplicate the
same ten methods into every one of them, since `[ParameterType]` is only *discovered* by a
per-assembly scan.

Checked directly against the code: `GherkinSuiteAttribute.StepAssembliesFor` always scans exactly
two assemblies per call - the test assembly that triggered it, and Pickle's own shared
built-ins assembly (`typeof(EventuallySteps).Assembly`) - never anything else, including
assemblies the test assembly references. So there is no "optional module a project references
and it just lights up" path through the scan model as it exists today.

But `StepPatternCompiler`'s custom-type registry (`_registry`) is a single
`private static readonly` field - one process-wide registry, not scoped per test assembly or per
scan. `ParameterTypes.Register<T>` (ADR 0015) writes directly into it and is documented as meant
to be called once, before the first scenario runs - e.g. from an `[InitializeOnLoadMethod]` -
specifically for registration that doesn't fit the scan model. Unity guarantees
`[InitializeOnLoadMethod]` methods run during Editor domain load/reload, which always completes
before NUnit's `IFixtureBuilder.BuildFrom` (what `[GherkinSuite]` implements, and what triggers
`PickleFeatureRun.For` for a given test assembly) can run - `BuildFrom` only fires once the Test
Runner or `-runTests` asks NUnit to discover tests, a later, on-demand event. So a single
`[InitializeOnLoadMethod]` registration is visible to every `[GherkinSuite]`-marked test assembly
in the project, with no race and no per-assembly duplication.

## Decision

Added a new sample, `Samples~/UnityParameterTypes`, registered in `package.json`'s `samples`
array alongside the existing `SphereDemo` sample. It ships one file,
`UnityParameterTypes.cs`, whose `internal static class UnityParameterTypes` has a single
`[InitializeOnLoadMethod]`-attributed `RegisterAll()` method calling `ParameterTypes.Register<T>`
for all ten types from ADR 0035, with the exact same literal syntax, regex, and converter bodies
already published in `docs/UNITY_PARAMETER_TYPES.md` (including the `LayerMask` name-trimming fix
from that page's own final review).

- The sample has its own Editor-only `.asmdef`
  (`com.hamersoft.pickle.Samples.UnityParameterTypes`), referencing Pickle's own Editor assembly
  by GUID - the same reference `SphereDemo`'s asmdef already uses - since
  `ParameterTypes.Register<T>` and `[InitializeOnLoadMethod]` are both Editor-only APIs.
- It ships under `Samples~` (the trailing `~` is Unity's own convention for a folder invisible to
  the compiler while inside the package) rather than a regular package folder, deliberately: any
  `.cs` file placed in a regular Pickle folder would be swept into Pickle's own Editor asmdef by
  Unity's normal folder-scoping rules, making it part of the one assembly `StepAssembliesFor`
  always scans - i.e. a de facto built-in, with one fixed syntax forced on every consumer. That is
  exactly what ADR 0021 and ADR 0035 already ruled out, and reusing the regular-folder path would
  have reopened it by accident. `Samples~` is the only way to ship real, compiling code that stays
  opt-in: it only compiles once a consumer explicitly imports it via Package Manager, into their
  own project.
- The markdown recipes in `docs/UNITY_PARAMETER_TYPES.md` stay as the documented reference and the
  starting point for a project that wants a different syntax than the sample ships with; the
  sample becomes the primary *consumption* path for a project that wants all ten with no setup
  beyond one import.
- Verified end-to-end (not just by inspection): the sample's exact file content was temporarily
  copied into `Tests/Editor/Discovery` (never committed there), so its real
  `[InitializeOnLoadMethod]` fired during a real Unity domain load, and
  `StepPatternCompiler.TryGetConverter` (internal, visible to `Tests.Editor` via the existing
  `[InternalsVisibleTo]`) was read directly to confirm all ten names registered with working
  converters, through the actual registry a `[Given]` pattern compiles against - not a
  reimplementation of the registration path.

## Consequences

- A project with any number of test assemblies gets all ten Unity parameter types with exactly
  one import, no per-assembly duplication - the limitation ADR 0035's copy-per-assembly approach
  had is resolved without any change to Pickle's scan model.
- `[GherkinSuite]` and this sample's registration remain independent: a project still needs one
  `[GherkinSuite]` marker per test assembly (unchanged), and imports this sample exactly once,
  anywhere - the two mechanisms operate at different scopes and don't interact.
- Still fully opt-in: a project that never imports the sample is completely unaffected, and the
  ten types remain non-built-ins exactly as ADR 0021/0035 decided.
- A project that wants a different literal syntax than the sample ships with either edits its own
  imported copy of the sample, or uses the markdown recipes' plain `[ParameterType]` form instead
  - both paths stay available side by side.

## References

- `docs/superpowers/specs/2026-11-26-unity-parameter-types-sample-design.md`
- ADR 0035 (the recipes this sample packages), ADR 0015 (`ParameterTypes.Register<T>`), ADR 0021
  (why these aren't built-ins)
- `Samples~/UnityParameterTypes/UnityParameterTypes.cs`,
  `Samples~/UnityParameterTypes/com.hamersoft.pickle.Samples.UnityParameterTypes.asmdef`
- `Editor/Execution/GherkinSuiteAttribute.cs` (`StepAssembliesFor`),
  `Editor/Discovery/ParameterTypeRegistry.cs` (`ParameterTypes.Register<T>`)
