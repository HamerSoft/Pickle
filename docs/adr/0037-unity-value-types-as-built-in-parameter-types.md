# 0037. Unity value types are true built-in Cucumber Expression parameter types

**Status:** Accepted; supersedes [0036](0036-unity-parameter-types-as-a-sample.md); partially supersedes [0021](0021-anonymous-and-additional-numeric-parameter-types.md) and [0035](0035-unity-parameter-type-recipes.md)
**Date:** 2026-11-26

## Context

ADR 0021 and ADR 0035 decided Unity value types (`Vector3`, `Color`, ...) could not be Pickle
built-ins, since no single literal syntax fits every project. ADR 0036 then shipped them as an
opt-in `Samples~` sample instead, registered via `ParameterTypes.Register<T>` from an
`[InitializeOnLoadMethod]`. The reporter decided, after seeing that sample, that zero-setup
availability matters more than per-project syntax override: a project that doesn't know to import
the sample gets nothing, and the reporter wants every project to get these ten types without any
action at all - the same way `{int}` already works.

Checked directly against the code before making this change: `StepPatternCompiler.BuiltInParameterTypeRegistry`
had two parallel structures - `_parameterTypes` (what `CucumberExpression` reads to compile a
`{name}` placeholder) and `_builtInNames` (checked first in `Register`, rejecting any of the eight
existing built-in names immediately). Every one of those eight entries was in both collections,
and none had a `_custom` dictionary entry - `TryGetConverter` only ever consulted `_custom`, so
every built-in converted purely through `ArgumentExtractor`'s fallback to
`System.Convert.ChangeType`, which cannot construct a `Vector3` from `"(1, 2, 3)"`. `Register`'s
first line rejects any name already in `_builtInNames`, so a name could never be both
"built-in, un-overridable" and hold a `_custom` converter - the two were structurally exclusive.
Something had to change in `BuiltInParameterTypeRegistry` itself for a built-in to carry a working
converter.

## Decision

`BuiltInParameterType` gained a fifth, optional constructor parameter and property,
`Func<string, object> Converter` (null for every pre-existing built-in, which still converts via
`Convert.ChangeType` exactly as before). `TryGetConverter` now also returns a built-in's
`Converter` when non-null, after its existing `_custom` check. Ten new entries were added to
`_parameterTypes` and `_builtInNames` - `vector2`, `vector3`, `vector2int`, `vector3int`,
`quaternion`, `color`, `color32`, `rect`, `rectint`, `layermask` - each with the exact regex and
converter body already published in `docs/UNITY_PARAMETER_TYPES.md` and previously shipped in the
now-removed sample (including the `LayerMask` name-trimming fix). `ArgumentExtractor` needed no
change: it already calls `StepPatternCompiler.TryGetConverter` unconditionally for any named
parameter type.

`Samples~/UnityParameterTypes` was deleted, along with its `package.json` entry - every type it
registered is now a true built-in, and its `[InitializeOnLoadMethod]` calling
`ParameterTypes.Register<Vector3>("vector3", ...)` would have thrown
`PickleParameterTypeConflictException` on every Editor load once `"vector3"` became a reserved
built-in name. `docs/UNITY_PARAMETER_TYPES.md` was rewritten from a copy-paste recipe page into a
plain reference for what each built-in's syntax is and why (e.g. the `Quaternion`-as-Euler
callout), with every `[ParameterType]`/registration framing removed.

Fixing this also surfaced a real regression: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`'s
`ColorParameterTypeSteps` fixture - the original ADR 0015 `{color}` motivating example - registered
its own custom `"color"` type, which now collides with the new built-in of the same name. Renamed
that fixture's type to `"swatch"`; no production behavior depends on the old name.

Verified on both runtimes per ADR 0001 (Mono `2022.3.16f1`, CoreCLR `7000.0.0a12`) at every task,
including the full suite (495 EditMode tests on Mono, 499 on CoreCLR, all green) - this changes
real conversion behavior, unlike ADR 0035/0036's documentation-only changes.

## Consequences

- `{vector2}`, `{vector3}`, `{vector2int}`, `{vector3int}`, `{quaternion}`, `{color}`,
  `{color32}`, `{rect}`, `{rectint}`, and `{layermask}` work in any step pattern with zero setup,
  in every Pickle project, with exactly the syntax `docs/UNITY_PARAMETER_TYPES.md` documents.
- These ten names are now permanently reserved and un-overridable, exactly like `int`/`float`/
  `word`/`string`/`long`/`double`/`byte`/`""` already were. `Register`ing any of them (via
  `[ParameterType]` or `ParameterTypes.Register<T>`) throws the same named
  `PickleParameterTypeConflictException` built-ins have always thrown. A project that wants a
  different literal syntax for one of these types must use a different name of its own (e.g.
  `{myvector3}`) via the existing custom-registration mechanism (ADR 0015) - it can no longer use
  the reserved name for anything else.
- **Breaking for an existing consumer who already used one of these ten names.** A project with
  its own `[ParameterType("color", ...)]` (the ADR 0015 motivating example itself did exactly
  this) or a `ParameterTypes.Register<T>("vector3", ...)` call now gets a loud failure instead of
  its previous behavior: the attribute path is recorded as an invalid definition and logged via
  `Debug.LogError` at scan time (not thrown, per ADR 0015's isolation principle), while the
  direct-call path throws `PickleParameterTypeConflictException` immediately, including from an
  `[InitializeOnLoadMethod]` on every Editor domain load. Either way, the fix is to rename the
  project's own registration to a different name (e.g. `{swatch}` instead of `{color}`, exactly
  the rename this change made to Pickle's own `GherkinSuiteAttributeTests` fixture).
- `Samples~/UnityParameterTypes` no longer exists; nothing references it.
- ADR 0021 and ADR 0035's built-in-name reasoning and syntax-choice reasoning both still stand -
  only their shared "these can't be built-ins" conclusion is superseded here. ADR 0036's entire
  premise (opt-in via a sample) no longer holds and is fully superseded.

## References

- `docs/superpowers/plans/2026-11-26-unity-parameter-types-as-builtins.md`
- `docs/superpowers/specs/2026-11-26-unity-parameter-types-as-builtins-design.md`
- ADR 0021, ADR 0035, ADR 0036 (superseded/partially superseded, see `docs/adr/README.md`)
- `Editor/Parsing/StepPatternCompiler.cs` (`BuiltInParameterType.Converter`,
  `BuiltInParameterTypeRegistry`), `docs/UNITY_PARAMETER_TYPES.md`
