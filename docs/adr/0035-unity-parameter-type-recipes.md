# 0035. Unity value-type Cucumber Expression parameter type recipes

**Status:** Partially superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md) (only the "not a built-in" decision; the type list and syntax choices this ADR records are unchanged and still Accepted)
**Date:** 2026-11-26

## Context

A Unity project's step definitions commonly need Unity value types as typed step arguments, e.g.
`Given the player moves to {vector3}`. Unlike a primitive (`{int}`, `{float}`, `{long}`, ...),
none of these types has one literal syntax that's right for every project - `"(1, 2, 3)"` vs
`"1,2,3"` for a `Vector3` is a project-specific call. ADR 0021 already ruled these out as new
built-ins for exactly this reason and split the question into its own backlog card. The existing
`[ParameterType]`/`ParameterTypes.Register<T>` mechanism (ADR 0015) already supports exactly this
- a project registers its own named type with its own regex and converter - but nothing decided
or documented a concrete set of literal syntaxes, so each project would otherwise invent its own
`Vector3` syntax from scratch.

## Decision

Ten recipes were decided and published as copy-paste `[ParameterType]` registrations in
`docs/UNITY_PARAMETER_TYPES.md`, linked from README's Documentation list:

| Type | Literal syntax | Converter |
|---|---|---|
| `Vector2` | `(1, 2)` | parse 2 floats |
| `Vector3` | `(1, 2, 3)` | parse 3 floats |
| `Vector2Int` | `(1, 2)` | parse 2 ints |
| `Vector3Int` | `(1, 2, 3)` | parse 3 ints |
| `Quaternion` | `(0, 90, 0)` as Euler degrees | `Quaternion.Euler(x, y, z)` |
| `Color` | `#RRGGBB` / `#RRGGBBAA` | `ColorUtility.TryParseHtmlString` |
| `Color32` | same hex as `Color` | parse as `Color`, implicit-convert |
| `Rect` | `(0, 0, 100, 50)` as `(x, y, width, height)` | parse 4 floats |
| `RectInt` | `(0, 0, 100, 50)` as `(x, y, width, height)` | parse 4 ints |
| `LayerMask` | `"Player"` or `"Player,Enemy"` | `LayerMask.GetMask(names)` |

- Every vector-shaped type (`Vector2`/`Vector3`/`Vector2Int`/`Vector3Int`/`Rect`/`RectInt`) uses
  the same parenthesized-tuple literal, for one consistent mental model across the whole page.
- `Color`/`Color32` use hex, matching how colors are normally specified in Unity/design tooling
  and mapping directly onto `ColorUtility.TryParseHtmlString` - no hand-rolled parsing needed.
- `Quaternion` is the one deliberate departure from "same tuple shape as `Vector3`": raw
  `(x, y, z, w)` quaternion components aren't something a person hand-writes in a feature file,
  so the documented literal is Euler-angle degrees, converted via `Quaternion.Euler`. The doc page
  calls this out explicitly next to the snippet so it reads as a documented decision, not an
  inconsistency.
- `LayerMask.GetMask` already returns the bitwise OR of every named layer, so a multi-name
  literal (`"Player,Enemy"`) needed no extra combination logic in the converter.
- Every numeric parse uses `CultureInfo.InvariantCulture`, matching the existing convention in
  `ArgumentExtractor.cs`/`ValueCoercion.cs`/`DataTableConverter.cs`.

`System.Uri` was considered and dropped: it's not a `UnityEngine` type, and converting a string to
`Uri` is a one-liner (`new Uri(raw)`) with no parsing complexity worth a documented recipe, unlike
the tuple/hex types above. Asset/resource-loading (`Resources.Load`, `StreamingAssets`,
Addressables, deep links) was also considered and dropped - loading an asset from a name or path
is a normal step-method body acting on a `{string}`/`{word}` argument it already has; no
parameter-type conversion is involved, so there was nothing to decide or document for it.

## Consequences

- No new Pickle runtime/engine code. `ArgumentExtractor`, `StepPatternCompiler`, and the
  `[ParameterType]`/`ParameterTypes.Register<T>` surface are unchanged - every recipe is built
  entirely on the existing mechanism from ADR 0015.
- A project copies and adapts a recipe from `docs/UNITY_PARAMETER_TYPES.md` rather than getting a
  built-in; registering a Unity value type as a new built-in was already ruled out by ADR 0021 and
  remains out of scope here.
- A project that needs a different literal syntax (e.g. bare `1,2,3` instead of `(1, 2, 3)`, or
  named colors instead of hex) adapts the published regex/converter rather than being stuck with a
  fixed built-in shape - the explicit tradeoff of a documented recipe over a built-in.
- `Uri` and asset/resource-loading content were explicitly excluded, not deferred; a future card
  would need its own case to reopen either.

## References

- `docs/superpowers/plans/2026-11-26-unity-parameter-types.md`
- `docs/superpowers/specs/2026-11-26-unity-parameter-types-design.md`
- Board card: `Pickle/boards/backlog/done/add-unity-specific-cucumber-expression-parameter-types.md`
- `docs/UNITY_PARAMETER_TYPES.md`
