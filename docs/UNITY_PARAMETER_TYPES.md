# Unity value-type parameter type recipes

A Unity project's step definitions commonly need Unity value types as typed step arguments, e.g.
`Given the player moves to {vector3}`. Unlike a primitive (`{int}`, `{float}`, ...), none of these
types has one literal syntax that's right for every project - `"(1, 2, 3)"` vs `"1,2,3"` for a
`Vector3` is a project-specific call, so Pickle doesn't ship them as built-ins.

Every recipe below is a plain `[ParameterType]` registration
([ADR 0015](adr/0015-custom-parameter-types.md)) - copy the snippet into your own test assembly
and adapt the literal syntax or converter to taste. These aren't Pickle built-ins; adding them as
built-ins was considered and explicitly ruled out in
[ADR 0021](adr/0021-anonymous-and-additional-numeric-parameter-types.md), since there's no single
syntax every project would agree on.

## Vector2

## Vector3

## Vector2Int

## Vector3Int

## Quaternion

## Color

## Color32

## Rect

## RectInt

## LayerMask
