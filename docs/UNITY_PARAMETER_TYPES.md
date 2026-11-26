# Unity value-type built-in parameter types

`Vector2`, `Vector3`, `Vector2Int`, `Vector3Int`, `Quaternion`, `Color`, `Color32`, `Rect`,
`RectInt`, and `LayerMask` are Pickle built-in Cucumber Expression parameter types - they work in
any `[Given]`/`[When]`/`[Then]` pattern with zero setup, exactly like `{int}` or `{float}` do
(e.g. `Given the player moves to {vector3}`). They're listed here, unlike `{int}`, because their
literal syntax isn't as self-evident - this page is the reference for what each one actually
accepts and why. See [ADR 0037](adr/0037-unity-value-types-as-built-in-parameter-types.md) for
the decision.

**Migrating:** these ten names are now reserved, the same way `int`/`float`/`long`/... already
were - a project with its own `[ParameterType("color", ...)]` or
`ParameterTypes.Register<T>("vector3", ...)` under one of these ten names needs to rename it to
something else (e.g. `{swatch}` instead of `{color}`). The attribute path logs the conflict via
`Debug.LogError` rather than aborting the scan; the direct-call path throws
`PickleParameterTypeConflictException` immediately, including from an `[InitializeOnLoadMethod]`
on every Editor domain load.

## Vector2

Literal syntax: `(x, y)`, e.g. `(1, 2)` or `(-1.5, 2)` for a negative component.

## Vector3

Literal syntax: `(x, y, z)`, e.g. `(1, 2, 3)` or `(-1.5, 2, 0)` for a negative component.

## Vector2Int

Literal syntax: `(x, y)`, with whole numbers only, e.g. `(1, 2)` or `(-1, 2)` for a negative
component.

## Vector3Int

Literal syntax: `(x, y, z)`, with whole numbers only, e.g. `(1, 2, 3)` or `(-1, 2, 0)` for a
negative component.

## Quaternion

Raw `(x, y, z, w)` quaternion components aren't something a person hand-writes in a feature file,
so this type's literal is **Euler-angle degrees**, not raw quaternion fields - the one deliberate
departure from "same tuple shape as `Vector3`" on this page. Example literal: `(0, 90, 0)` for a
90-degree yaw.

## Color

Literal syntax: `#RRGGBB` (opaque) or `#RRGGBBAA` (with alpha), e.g. `#FF0000` or `#FF0000FF`.

## Color32

Same hex syntax as `Color`.

## Rect

Literal syntax: `(x, y, width, height)` - a position plus a size, not two corner points, e.g.
`(0, 0, 100, 50)`.

## RectInt

Same shape as `Rect`, with whole numbers only: `(x, y, width, height)`, e.g. `(0, 0, 100, 50)`.

## LayerMask

Literal syntax: a quoted, comma-separated layer-name list, e.g. `"Player"` or `"Player, Enemy"`.
This resolves to the bitwise OR of every named layer's bits, so `"Player, Enemy"` sets both
layers' bits, not just the first name's. A name that isn't a defined layer throws, rather than
silently resolving to an empty mask.
