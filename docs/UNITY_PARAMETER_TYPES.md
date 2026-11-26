# Unity value-type parameter type recipes

A Unity project's step definitions commonly need Unity value types as typed step arguments, e.g.
`Given the player moves to {vector3}`. Unlike a primitive (`{int}`, `{float}`, ...), none of these
types has one literal syntax that's right for every project - `"(1, 2, 3)"` vs `"1,2,3"` for a
`Vector3` is a project-specific call, so Pickle doesn't ship them as built-ins.

**The easiest way to get all ten:** import the **Unity Parameter Types** sample from this
package's Samples tab in Package Manager. It registers every type below once, via
`ParameterTypes.Register<T>` ([ADR 0015](adr/0015-custom-parameter-types.md)) called from an
`[InitializeOnLoadMethod]`, which Unity always runs before any test assembly's steps are
discovered. Import it exactly once, anywhere in your project - unlike a `[GherkinSuite]` marker,
which you still need one of per test assembly so Pickle knows to fan out *that* assembly's
`.feature` files, this sample's registration applies process-wide, so it covers every test
assembly in a multi-assembly project with no per-assembly setup. See
[ADR 0036](adr/0036-unity-parameter-types-as-a-sample.md) for why.

Each recipe below is also a plain `[ParameterType]` registration you can copy into your own test
assembly instead, and adapt the literal syntax or converter to taste - useful if you only need
one or two types, or want a different syntax than the sample ships with. These aren't Pickle
built-ins either way; adding them as built-ins was considered and explicitly ruled out in
[ADR 0021](adr/0021-anonymous-and-additional-numeric-parameter-types.md), since there's no single
syntax every project would agree on.

## Setup

Every recipe below is a bare static method - add it to any `static class` in your test assembly
(they can all live in the same class; none of them declare their own). Each needs these usings:

```csharp
using System.Globalization;
using System.Linq; // LayerMask only
using HamerSoft.Pickle.Editor.Discovery; // [ParameterType]
using UnityEngine;
```

## Vector2

Literal syntax: `(x, y)`, e.g. `(1, 2)` or `(-1.5, 2)` for a negative component.

```csharp
[ParameterType("vector2", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)")]
public static Vector2 ParseVector2(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new Vector2(
        float.Parse(parts[0], CultureInfo.InvariantCulture),
        float.Parse(parts[1], CultureInfo.InvariantCulture));
}
```

## Vector3

Literal syntax: `(x, y, z)`, e.g. `(1, 2, 3)` or `(-1.5, 2, 0)` for a negative component.

```csharp
[ParameterType("vector3", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)")]
public static Vector3 ParseVector3(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new Vector3(
        float.Parse(parts[0], CultureInfo.InvariantCulture),
        float.Parse(parts[1], CultureInfo.InvariantCulture),
        float.Parse(parts[2], CultureInfo.InvariantCulture));
}
```

## Vector2Int

Literal syntax: `(x, y)`, with whole numbers only, e.g. `(1, 2)` or `(-1, 2)` for a negative
component.

```csharp
[ParameterType("vector2int", @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*\)")]
public static Vector2Int ParseVector2Int(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new Vector2Int(
        int.Parse(parts[0], CultureInfo.InvariantCulture),
        int.Parse(parts[1], CultureInfo.InvariantCulture));
}
```

## Vector3Int

Literal syntax: `(x, y, z)`, with whole numbers only, e.g. `(1, 2, 3)` or `(-1, 2, 0)` for a
negative component.

```csharp
[ParameterType("vector3int", @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\)")]
public static Vector3Int ParseVector3Int(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new Vector3Int(
        int.Parse(parts[0], CultureInfo.InvariantCulture),
        int.Parse(parts[1], CultureInfo.InvariantCulture),
        int.Parse(parts[2], CultureInfo.InvariantCulture));
}
```

## Quaternion

Raw `(x, y, z, w)` quaternion components aren't something a person hand-writes in a feature file,
so this recipe's literal is **Euler-angle degrees**, not raw quaternion fields - the one
deliberate departure from "same tuple shape as `Vector3`" on this page. Example literal:
`(0, 90, 0)` for a 90-degree yaw.

```csharp
[ParameterType("quaternion", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)")]
public static Quaternion ParseQuaternion(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return Quaternion.Euler(
        float.Parse(parts[0], CultureInfo.InvariantCulture),
        float.Parse(parts[1], CultureInfo.InvariantCulture),
        float.Parse(parts[2], CultureInfo.InvariantCulture));
}
```

## Color

Literal syntax: `#RRGGBB` (opaque) or `#RRGGBBAA` (with alpha), e.g. `#FF0000` or `#FF0000FF`.

```csharp
[ParameterType("color", @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?")]
public static Color ParseColor(string raw)
{
    ColorUtility.TryParseHtmlString(raw, out var color);
    return color;
}
```

## Color32

Same hex syntax as `Color`, converted via `Color` first - `Color` has an implicit conversion to
`Color32`, so this method's body is identical to `ParseColor`'s apart from its declared return
type.

```csharp
[ParameterType("color32", @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?")]
public static Color32 ParseColor32(string raw)
{
    ColorUtility.TryParseHtmlString(raw, out var color);
    return color;
}
```

## Rect

Literal syntax: `(x, y, width, height)` - a position plus a size, not two corner points, e.g.
`(0, 0, 100, 50)`.

```csharp
[ParameterType("rect", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)")]
public static Rect ParseRect(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new Rect(
        float.Parse(parts[0], CultureInfo.InvariantCulture),
        float.Parse(parts[1], CultureInfo.InvariantCulture),
        float.Parse(parts[2], CultureInfo.InvariantCulture),
        float.Parse(parts[3], CultureInfo.InvariantCulture));
}
```

## RectInt

Same shape as `Rect`, with whole numbers only: `(x, y, width, height)`, e.g. `(0, 0, 100, 50)`.

```csharp
[ParameterType("rectint", @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\)")]
public static RectInt ParseRectInt(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new RectInt(
        int.Parse(parts[0], CultureInfo.InvariantCulture),
        int.Parse(parts[1], CultureInfo.InvariantCulture),
        int.Parse(parts[2], CultureInfo.InvariantCulture),
        int.Parse(parts[3], CultureInfo.InvariantCulture));
}
```

## LayerMask

Literal syntax: a quoted, comma-separated layer-name list, e.g. `"Player"` or `"Player, Enemy"`.
`LayerMask.GetMask` already returns the bitwise OR of every named layer, so `"Player, Enemy"`
resolves to both layers' bits set, not just the first name's. Each name is trimmed after
splitting - without that, a space after the comma (which the pattern allows, since some built-in
layer names contain one, e.g. "Ignore Raycast") would leave a leading space on every name but the
first, which `LayerMask.GetMask` silently fails to match, dropping that layer from the mask with
no error.

```csharp
[ParameterType("layermask", "\"[A-Za-z0-9_ ]+(?:,[A-Za-z0-9_ ]+)*\"")]
public static LayerMask ParseLayerMask(string raw)
{
    var names = raw.Trim('"').Split(',').Select(n => n.Trim()).ToArray();
    return LayerMask.GetMask(names);
}
```
