---
title: Add Unity-specific Cucumber Expression parameter types
date: 2026-11-26
reporter: Ruben Hamers
status: design
---

# Add Unity-specific Cucumber Expression parameter types

## Intent and why

From `Pickle/boards/backlog/todo/add-unity-specific-cucumber-expression-parameter-types.md`: a
Unity project's step definitions commonly need Unity value types (`Vector3`, `Color`, ...) as
typed step arguments, e.g. `Given the player moves to {vector3}`. Unlike `{int}`/`{long}`/
`{double}`/`{byte}` (ADR 0021), none of these has one literal syntax that's right for every
project - `"(1, 2, 3)"` vs `"1,2,3"` for a `Vector3` is a project-specific call. ADR 0021 already
ruled out adding these as new built-ins for exactly this reason and split the question into this
card.

The existing `[ParameterType]`/`ParameterTypes.Register<T>` mechanism (ADR 0015) already supports
exactly this: a project registers its own named type with its own regex and converter. Nothing
about that mechanism needs to change. What's missing is a decided, documented set of literal
syntaxes and example registrations a project can copy in and adapt, instead of each project
inventing its own `Vector3` syntax from scratch.

## Goals

- Decide one literal syntax per Unity type below, and document a working `[ParameterType]`
  registration for each as a copy-paste recipe.
- Cover: `Vector2`, `Vector3`, `Vector2Int`, `Vector3Int`, `Quaternion`, `Color`, `Color32`,
  `Rect`, `RectInt`, `LayerMask`.
- Publish the recipes as a new docs page, linked from README's Documentation list.
- Record the decision (type list, chosen syntaxes, what was explicitly ruled out) as an ADR,
  matching the existing record of every other parameter-type decision (ADR 0015, 0018, 0020,
  0021, 0022, 0023).

## Non-goals

- No new Pickle runtime/engine code. `ArgumentExtractor`, `StepPatternCompiler`, and the
  `[ParameterType]`/`ParameterTypes.Register<T>` surface are unchanged - this card is examples
  and documentation built entirely on the existing mechanism.
- No new built-in parameter types. ADR 0021 already decided Unity types are project-supplied,
  not built-in; this card doesn't revisit that.
- No `System.Uri` recipe. Considered and dropped: it's not a `UnityEngine` type, and converting a
  string to `Uri` is a one-liner (`new Uri(raw)`) with no parsing complexity worth a documented
  recipe, unlike the tuple/hex types below.
- No asset/resource-loading content (`Resources.Load`, `StreamingAssets`, Addressables, deep
  links). Loading an asset from a name or path is a normal step-method body acting on a
  `{string}`/`{word}` argument it already has - no parameter-type conversion is involved, so
  there's nothing new to build or document for it. Raised and explicitly ruled out during
  brainstorming, not deferred.

## Approaches considered

1. **New docs page, `docs/UNITY_PARAMETER_TYPES.md`** - chosen. One section per type: why, the
   literal syntax, the full `[ParameterType]` snippet. Matches the existing precedent of
   `docs/TEST_DISCOVERY.md` (a dedicated walkthrough page linked from README), stays cheap to
   maintain, and keeps the recipes separate from the quick-start/getting-started content.
2. **Add a section to README** - rejected. Ten types' worth of registration snippets would make
   the quick-start README substantially longer; README stays focused on getting a first feature
   file running.
3. **New `Samples~` project demonstrating the types in real steps** - rejected for this card.
   Heavier to build and maintain than a docs page, and nothing in the card asks for a runnable
   demo scene; a docs page with working, copy-paste-able code already gives a project everything
   it needs. Could be revisited later as a separate addition if a runnable reference proves
   useful.

## Decisions

### Type list and literal syntax

| Type | Literal syntax | Converter sketch |
|---|---|---|
| `Vector2` | `(1, 2)` | split on `,` inside parens, parse 2 floats |
| `Vector3` | `(1, 2, 3)` | split on `,` inside parens, parse 3 floats |
| `Vector2Int` | `(1, 2)` | same split, parse 2 ints |
| `Vector3Int` | `(1, 2, 3)` | same split, parse 3 ints |
| `Quaternion` | `(0, 90, 0)` as **Euler degrees** | parse 3 floats, `Quaternion.Euler(x, y, z)` |
| `Color` | `#RRGGBB` / `#RRGGBBAA` | `ColorUtility.TryParseHtmlString` |
| `Color32` | same hex as `Color` | parse as `Color`, construct `Color32` from it |
| `Rect` | `(0, 0, 100, 50)` as `(x, y, width, height)` | parse 4 floats |
| `RectInt` | `(0, 0, 100, 50)` as `(x, y, width, height)` | parse 4 ints |
| `LayerMask` | `"Player"` or `"Player,Enemy"` | `LayerMask.GetMask(names)` |

Settled directly with the reporter:

- Vector-shaped types (`Vector2`/`Vector3`/`Vector2Int`/`Vector3Int`/`Rect`/`RectInt`) all use the
  same parenthesized-tuple syntax, for one consistent mental model across the whole page.
- `Color`/`Color32` use hex (`#RRGGBB`/`#RRGGBBAA`), matching how colors are normally specified in
  Unity/design tooling and mapping directly onto `ColorUtility.TryParseHtmlString` - no hand-rolled
  parsing needed.
- `Quaternion` is the one deliberate deviation from "same tuple shape as `Vector3`": raw
  `(x, y, z, w)` quaternion components aren't something a person hand-writes in a feature file, so
  the documented literal is Euler-angle degrees (`(0, 90, 0)`), converted via `Quaternion.Euler`.
  This is flagged explicitly in the doc page itself so it doesn't read as an inconsistency.

### Doc structure

`docs/UNITY_PARAMETER_TYPES.md`: a short intro (why this exists, pointing at ADR 0015 for the
mechanism and ADR 0021 for why these aren't built-ins), then one subsection per type in the table
above, each with: the literal syntax, a one-line why, and a complete `[ParameterType]` snippet
(static method, same shape as the existing examples in
`Tests/Editor/Discovery/ParameterTypeRegistryTests.cs`) a project can paste into its own test
assembly and use immediately. README's Documentation list gains one new bullet pointing at it,
next to the `TEST_DISCOVERY.md` entry.

### ADR

A new ADR (next number after 0034) records this card's decision: the type list, the chosen
syntax per type (including the Quaternion-as-Euler call), and that `Uri` and asset/resource
loading were considered and explicitly excluded - following the four-part format already used by
ADR 0015/0018/0020/0021/0022/0023.

## What's left to the builder

- Exact ADR number (next available after 0034) and its filename.
- Exact wording/ordering of the doc page's sections and intro paragraph.
- Whether the board card moves straight to `done` on completion or needs any Open-Questions text
  updated first - follow the existing precedent of other completed parameter-type cards (e.g.
  `done/add-more-built-in-cucumber-expression-parameter-types.md`,
  `done/add-the-anonymous-parameter-type.md`).
