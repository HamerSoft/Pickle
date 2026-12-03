# Built-in parameter types

## Cucumber built-ins

| Placeholder | .NET type | Notes |
|---|---|---|
| `{int}` | `int` | |
| `{long}` | `long` | |
| `{float}` | `double` | |
| `{double}` | `double` | same regex as `{float}`, kept distinct for naming clarity |
| `{byte}` | `byte` | |
| `{word}` | `string` | one word, no whitespace |
| `{string}` | `string` | quoted |
| `{}` | `object` | anonymous - untyped capture, zero conversion |

## Unity value-type built-ins

| Placeholder | .NET type | Literal syntax | Example |
|---|---|---|---|
| `{vector2}` | `Vector2` | `(x, y)` | `(1, 2)` |
| `{vector3}` | `Vector3` | `(x, y, z)` | `(1, 2, 3)` |
| `{vector2int}` | `Vector2Int` | `(x, y)`, whole numbers | `(1, 2)` |
| `{vector3int}` | `Vector3Int` | `(x, y, z)`, whole numbers | `(1, 2, 3)` |
| `{quaternion}` | `Quaternion` | `(x, y, z)` Euler degrees | `(0, 90, 0)` -> `Quaternion.Euler(0,90,0)` |
| `{color}` | `Color` | `#RRGGBB` or `#RRGGBBAA` | `#FF0000` |
| `{color32}` | `Color32` | same hex syntax as `{color}` | `#00FF00` |
| `{rect}` | `Rect` | `(x, y, width, height)` | `(0, 0, 100, 50)` |
| `{rectint}` | `RectInt` | same shape, whole numbers | `(0, 0, 100, 50)` |
| `{layermask}` | `LayerMask` | quoted, comma-separated layer names | `"Player, Enemy"` (OR of bits) |

Example: `Given the player moves to {vector3}` matches `Given the player moves to (1, 2, 3)`.

See `docs/UNITY_PARAMETER_TYPES.md` in the Pickle package for the full reference.

## Reserved names

All of the above names are reserved exactly like a built-in keyword - a project's own
`[ParameterType("color", ...)]` or `ParameterTypes.Register<T>("vector3", ...)` must pick a
different name (e.g. `{swatch}`); built-ins can never be overridden.
