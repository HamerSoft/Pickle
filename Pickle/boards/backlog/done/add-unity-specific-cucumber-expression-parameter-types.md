---
title: Add Unity-specific Cucumber Expression parameter types
reporter: Ruben Hamers
labels:
    - group-2-parameter-types-and-table-conversion
priority: low
links:
    - type: relates-to
      card: add-more-built-in-cucumber-expression-parameter-types
---

## Behaviour

The built-in Cucumber Expression parameter types this package ships - the pre-existing `{int}`,
`{float}`, `{word}`, `{string}`, plus `{long}`, `{double}`, `{byte}`, and the anonymous `{}` added
by this group's work - cover primitives. A Unity project's step definitions commonly also need
Unity value types such as `Vector2`, `Vector3`, `Color`, and `Quaternion` - for example
`Given the player moves to {vector3}`.

Unlike a primitive, none of these has a sensible built-in regex/converter pair that would work for
every project without project code - there is no single literal syntax a Unity type's value should
be written as in a step (for example `"(1, 2, 3)"` vs `"1,2,3"` for a `Vector3`), and that choice is
project-specific. So this would not be a new built-in the way `{long}`/`{double}`/`{byte}` are;
it needs a project-supplied conversion via the existing `[ParameterType]`/`ParameterTypes.Register<T>`
mechanism (ADR 0015), with each Unity type's literal syntax decided and registered by the project
that needs it.

## Open Questions

- ~~Which Unity types are worth documenting/providing example `[ParameterType]` registrations for
  (`Vector2`, `Vector3`, `Color`, `Quaternion`, others)?~~ Ten: `Vector2`, `Vector3`, `Vector2Int`,
  `Vector3Int`, `Quaternion`, `Color`, `Color32`, `Rect`, `RectInt`, `LayerMask`. `System.Uri` and
  asset/resource-loading were considered and explicitly excluded (not a `UnityEngine` type /
  not a parameter-type concern at all).
- ~~What literal syntax should each type accept in a step - for example `(1, 2, 3)`, `1,2,3`, or a
  named form such as `Color` hex or named colours?~~ A parenthesized tuple for every vector-shaped
  type (`(1, 2, 3)`), hex for `Color`/`Color32` (`#RRGGBB`/`#RRGGBBAA`), Euler-angle degrees for
  `Quaternion` (`(0, 90, 0)`, via `Quaternion.Euler`), and a quoted comma-separated name list for
  `LayerMask` (`"Player,Enemy"`).

## Progress

**2026-11-26:** Done. Published as `docs/UNITY_PARAMETER_TYPES.md` (ten copy-paste
`[ParameterType]` recipes), linked from README's Documentation list. No new Pickle runtime code -
every recipe is built entirely on the existing `[ParameterType]`/`ParameterTypes.Register<T>`
mechanism (ADR 0015).

Design doc: `docs/superpowers/specs/2026-11-26-unity-parameter-types-design.md`. Plan:
`docs/superpowers/plans/2026-11-26-unity-parameter-types.md`. ADR:
`docs/adr/0035-unity-parameter-type-recipes.md`.

**2026-11-26 (follow-up):** The reporter asked for real shipped code instead of copy-paste
markdown, and raised that copying `[ParameterType]` methods per test assembly doesn't scale to a
project with multiple test assemblies. Added a new `Samples~/UnityParameterTypes` sample:
imported once, anywhere in the project, it registers all ten types via
`ParameterTypes.Register<T>` from a single `[InitializeOnLoadMethod]`, which applies to every
`[GherkinSuite]`-marked test assembly with no per-assembly duplication. Design doc:
`docs/superpowers/specs/2026-11-26-unity-parameter-types-sample-design.md`. ADR:
`docs/adr/0036-unity-parameter-types-as-a-sample.md`.

**2026-11-26 (follow-up 2):** The reporter decided zero-setup matters more than per-project syntax
override and asked for these to work like `{int}` does, with no import step at all. All ten are
now true Pickle built-ins - `{vector2}`, `{vector3}`, `{vector2int}`, `{vector3int}`,
`{quaternion}`, `{color}`, `{color32}`, `{rect}`, `{rectint}`, `{layermask}` work with zero setup
in every project, and registering any of the ten names yourself now throws the same "built-in,
cannot be registered" error `{int}` already gives. `Samples~/UnityParameterTypes` is removed -
fully subsumed, since every type it registered is now built-in. Verified on both runtimes per ADR
0001 (Mono 495/495, CoreCLR 499/499 EditMode tests green). Design doc:
`docs/superpowers/specs/2026-11-26-unity-parameter-types-as-builtins-design.md`. Plan:
`docs/superpowers/plans/2026-11-26-unity-parameter-types-as-builtins.md`. ADR:
`docs/adr/0037-unity-value-types-as-built-in-parameter-types.md`.
