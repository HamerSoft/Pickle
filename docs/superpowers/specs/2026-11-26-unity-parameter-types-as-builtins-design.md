---
title: Make the ten Unity value types true built-in Cucumber Expression parameter types
date: 2026-11-26
reporter: Ruben Hamers
status: design
---

# Make the ten Unity value types true built-in Cucumber Expression parameter types

## Intent and why

The reporter decided, after shipping both the markdown recipes (ADR 0035) and the
`Samples~/UnityParameterTypes` opt-in sample (ADR 0036), that neither goes far enough: a project
that doesn't know to copy the recipe or import the sample gets nothing. The decision now is for
`Vector2`, `Vector3`, `Vector2Int`, `Vector3Int`, `Quaternion`, `Color`, `Color32`, `Rect`,
`RectInt`, and `LayerMask` to work out of the box, with zero setup, in every Pickle project - the
same way `{int}` does. This explicitly supersedes ADR 0021 and ADR 0035's shared reasoning ("no
single literal syntax every project would agree on, so these can't be built-ins") and ADR 0036's
"still fully opt-in" consequence - the literal syntax already decided in ADR 0035 (parenthesized
tuples, hex colors, Euler-angle `Quaternion`, quoted `LayerMask` list) becomes permanent and
un-overridable, exactly like `{int}`'s meaning is.

## Checked directly against the code

`StepPatternCompiler.BuiltInParameterTypeRegistry` has two parallel structures: `_parameterTypes`
(what `CucumberExpression` reads to compile a `{name}` placeholder) and `_builtInNames` (checked
first in `Register`, which throws immediately for any of these eight names: `int`, `float`,
`word`, `string`, `long`, `double`, `byte`, `""`). Every one of today's eight built-in entries is
in *both* collections, and *none* of them has a `_custom` dictionary entry - `TryGetConverter`
only ever consults `_custom`, so all eight built-ins convert purely through
`ArgumentExtractor`'s fallback to `System.Convert.ChangeType`. That fallback cannot construct a
`Vector3` from `"(1, 2, 3)"` - this is the exact problem ADR 0015's own `{color}` motivating
example hit for *custom* types, and it applies here too. A "built-in" that only adds a name and a
regex, with no converter, would compile `{vector3}` but throw at conversion time for every
capture.

`Register`'s very first line rejects any name already in `_builtInNames`, which means a name can
never be *both* "built-in, un-overridable" *and* hold a `_custom` converter entry under today's
code - the two are structurally exclusive. Something has to change in
`BuiltInParameterTypeRegistry` itself for a built-in to carry a working converter.

## Goals

- `{vector2}`, `{vector3}`, `{vector2int}`, `{vector3int}`, `{quaternion}`, `{color}`,
  `{color32}`, `{rect}`, `{rectint}`, `{layermask}` work in any `[Given]`/`[When]`/`[Then]`
  pattern with zero setup - no `[ParameterType]` attribute, no `ParameterTypes.Register<T>` call,
  no sample import - in every project that references Pickle.
- Each converts via the exact syntax and converter logic already published in
  `docs/UNITY_PARAMETER_TYPES.md` and shipped in the sample (including the `LayerMask`
  name-trimming fix).
- Registering any of these ten names via `[ParameterType]` or `ParameterTypes.Register<T>` is a
  loud, named conflict error, exactly like registering `int` or `float` is today - not a silent
  override and not a generic "different pattern already registered" message.
- `UseForSnippets` stays `false` for all ten, matching every non-primitive built-in added in ADR
  0021 (`long`/`double`/`byte`/`""`) - none of them should start appearing as a suggested type for
  an arbitrary missing-step literal.
- Verified on both runtimes per ADR 0001 (Mono and CoreCLR), since this changes Pickle's own
  conversion behavior, unlike ADR 0035/0036's documentation-only changes.

## Non-goals

- No change to the four *original* built-ins (`int`/`float`/`word`/`string`) or the four ADR 0021
  additions (`long`/`double`/`byte`/`""`) - they keep converting via `Convert.ChangeType` exactly
  as today.
- No new public API. `ArgumentExtractor`'s conversion flow and `StepPatternCompiler`'s public
  surface (`Compile`, `CompileStep`, `IsRawRegex`) are unchanged; only
  `BuiltInParameterTypeRegistry`'s internals grow a converter slot for its own entries.
- The `Samples~/UnityParameterTypes` sample and `docs/UNITY_PARAMETER_TYPES.md`'s markdown
  recipes are not deleted in this change - superseding them is this spec's decision to record,
  but removing now-redundant content is left to the builder to judge (see below).

## Approaches considered

1. **Give every `BuiltInParameterType` entry an optional `Func<string, object>` converter**,
   consulted by a new registry method the ten Unity entries use and the eight existing entries
   leave `null` (falling through to today's `ChangeType` behavior exactly as now). Chosen: the
   smallest change that lets a built-in carry a converter without touching the eight existing
   entries' behavior, and it keeps "is this name built-in" answered by one check
   (`_builtInNames`) rather than splitting built-ins across two unrelated registries.
2. **A second, parallel dictionary of built-in converters**, checked by `TryGetConverter`
   alongside `_custom`. Rejected: two dictionaries (`_custom` for registered types, a new one for
   built-ins-with-converters) answering the same "does this name have a converter" question is
   more state to keep in sync than giving `BuiltInParameterType` itself an optional converter.
3. **Keep using the existing custom-registration path (`[ParameterType]` inside Pickle's own
   built-ins assembly, or a `ParameterTypes.Register<T>` call from Pickle's own static
   initializer), relying on it always being scanned/run** - rejected even though it would work
   mechanically (Pickle's own assembly is always in `StepAssembliesFor`): it answers "no setup
   needed" but not "no override, named built-in error" - a consumer registering their own
   `vector3` would hit the generic `PickleParameterTypeConflictException` conflict message
   instead of the dedicated "built-in, cannot be registered" one, and `UseForSnippets`/weight
   semantics for a `_custom` entry don't match a true built-in's. The reporter asked for these to
   behave like `{int}`, not like a custom type that merely happens to always be present.

## What's left to the builder

- Exact converter bodies: identical to `Samples~/UnityParameterTypes/UnityParameterTypes.cs`'s
  ten private methods (same regex, same `CultureInfo.InvariantCulture` parsing, same `LayerMask`
  trim fix) - copy them in, don't re-derive them.
- Whether `docs/UNITY_PARAMETER_TYPES.md` and `Samples~/UnityParameterTypes` get deleted, trimmed
  to a note pointing at the new built-ins, or left as-is for a project that wants a different
  syntax (still possible via a *different* name, e.g. `{myvector3}`, since the ten chosen names
  are now reserved). Judge once the builtin behavior is in and tested; leaning toward trimming
  both to a short "these are now built-in; here's what they do" note rather than deleting the
  syntax rationale, since ADR 0035's per-type reasoning (e.g. why `Quaternion` is Euler degrees)
  is still worth keeping somewhere.
- ADR number (next after 0036) and whether it fully supersedes 0021/0035/0036 or only amends
  their "not built-in" conclusion while keeping their syntax-choice reasoning intact (the latter
  reads more honest to the actual history).
