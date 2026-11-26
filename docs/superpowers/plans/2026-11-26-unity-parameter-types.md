# Unity-specific Cucumber Expression Parameter Types Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Publish a new docs page with ten copy-paste `[ParameterType]` recipes (`Vector2`, `Vector3`, `Vector2Int`, `Vector3Int`, `Quaternion`, `Color`, `Color32`, `Rect`, `RectInt`, `LayerMask`), each with a decided literal syntax and a working converter, so a Unity project doesn't have to invent its own `Vector3` syntax from scratch.

**Architecture:** No change to Pickle itself - every recipe is built entirely on the existing `[ParameterType(name, pattern)]` attribute mechanism (ADR 0015). This plan only produces documentation (a new `docs/UNITY_PARAMETER_TYPES.md`, a README link, and ADR 0035) plus throwaway scratch tests used solely to prove each recipe's regex and converter are correct before publishing them - the scratch tests are never committed.

**Tech Stack:** Markdown (the deliverable), C# recipe snippets targeting Unity's `UnityEngine` types (`Vector2`/`Vector3`/`Vector2Int`/`Vector3Int`/`Quaternion`/`Color`/`Color32`/`Rect`/`RectInt`/`LayerMask`), verified with a temporary NUnit Editor test per task via Unity Test Framework.

**Spec:** `docs/superpowers/specs/2026-11-26-unity-parameter-types-design.md`

## Global Constraints

- No new Pickle runtime/engine code ships. `ArgumentExtractor`, `StepPatternCompiler`, and the `[ParameterType]`/`ParameterTypes.Register<T>` surface are untouched.
- Every recipe's numeric parsing uses `CultureInfo.InvariantCulture` (`float.Parse`/`int.Parse`), matching the existing convention in `ArgumentExtractor.cs`, `ValueCoercion.cs`, and `DataTableConverter.cs` - a project running under a non-English OS locale must not get a different parse result.
- Vector-shaped types (`Vector2`/`Vector3`/`Vector2Int`/`Vector3Int`/`Rect`/`RectInt`) all use the same parenthesized-tuple literal syntax (spec's Decisions section); `Quaternion` is the one deliberate exception, documented as Euler-angle degrees via `Quaternion.Euler`, not raw quaternion components.
- `Color`/`Color32` use `#RRGGBB`/`#RRGGBBAA` hex via `ColorUtility.TryParseHtmlString` - no hand-rolled color parsing.
- No `Uri` recipe, no asset/resource-loading content (both explicitly out of scope per the spec's Non-goals).
- Dual-runtime verification (ADR 0001: Mono `2022.3.16f1` + CoreCLR `7000.0.0a12`) does **not** apply to this plan - there is no Pickle runtime behavior to diverge between backends, only Markdown and throwaway scratch tests used to validate that Markdown. Verify once, against Mono (`2022.3.16f1`), which is enough to prove each snippet compiles and the regex/converter behave as documented.

## Review Focus

- **A tuple regex must accept a negative component**, e.g. `Vector3`'s `(-1.5, 2, 0)` - a real Unity position routinely has a negative coordinate; a pattern that only matches `\d+` would silently reject half of all realistic literals. Owned by Task 2.
- **`Color`'s pattern must accept both the 6-digit and 8-digit hex forms** (`#RRGGBB` and `#RRGGBBAA`) - the doc advertises both; a pattern or test that only exercises one would ship a recipe that silently fails on the other. Owned by Task 4.
- **`LayerMask`'s multi-name literal must produce the bitwise-OR of every named layer**, not just the first one - `"Player,Enemy"` is a documented literal; a converter or test that only checks a single-name input would miss a combination bug. Owned by Task 5.
- **The `Quaternion` recipe must read as Euler degrees, not raw quaternion fields**, and say so explicitly in the doc text next to the snippet - since it's the one type whose literal shape deliberately departs from "same tuple shape as `Vector3`," silence here would read as an inconsistency rather than a documented decision. Owned by Task 3.
- **Every regex must actually match its own documented example literal** - a copy-paste recipe whose own doc example fails against its own pattern is worse than no recipe at all. Owned by Tasks 2-5, one scratch-test assertion per type using the exact literal shown in that type's doc section.

---

### Task 1: Scaffold `docs/UNITY_PARAMETER_TYPES.md` and link it from README

**Files:**
- Create: `docs/UNITY_PARAMETER_TYPES.md`
- Modify: `README.md` (Documentation list, after the `docs/CORECLR_SUPPORT.md` bullet, before `docs/adr/`)

**Interfaces:**
- Produces: the page's intro and a `## <Type>` heading placeholder for each of the ten types (Vector2, Vector3, Vector2Int, Vector3Int, Quaternion, Color, Color32, Rect, RectInt, LayerMask), in that order - Tasks 2-5 each fill in their own headings' bodies and must not rename them.

No code test for this task - it's prose scaffolding. Verification is a direct read-back.

- [ ] **Step 1: Write the page's intro**

In `docs/UNITY_PARAMETER_TYPES.md`, write a short intro covering: why this page exists (a Unity project's steps commonly need `Vector3`/`Color`/etc. arguments, and unlike a primitive there's no single literal syntax that's right for every project); that every recipe here is a plain `[ParameterType]` registration (link to `docs/adr/0015-custom-parameter-types.md`) a project copies into its own test assembly and adapts; and that these aren't Pickle built-ins (link to `docs/adr/0021-anonymous-and-additional-numeric-parameter-types.md`, which explicitly ruled that out). Add the ten empty `## <Type>` headings in the order listed above.

- [ ] **Step 2: Add the README bullet**

Insert, after the `docs/CORECLR_SUPPORT.md` bullet and before the `docs/adr/` bullet:

```markdown
- [`docs/UNITY_PARAMETER_TYPES.md`](docs/UNITY_PARAMETER_TYPES.md) — copy-paste `[ParameterType]`
  recipes for common Unity value types (`Vector3`, `Color`, `Quaternion`, ...) in a step pattern.
```

- [ ] **Step 3: Verify**

Run: `grep -c "UNITY_PARAMETER_TYPES" README.md`
Expected: `1`

Run: `grep -c "^## " docs/UNITY_PARAMETER_TYPES.md`
Expected: `10`

- [ ] **Step 4: Commit**

```bash
git add docs/UNITY_PARAMETER_TYPES.md README.md
git commit -m "docs: scaffold the Unity parameter type recipes page"
```

---

### Task 2: Vector & Rect tuple-syntax recipes

**Files:**
- Modify: `docs/UNITY_PARAMETER_TYPES.md` (fills the `Vector2`, `Vector3`, `Vector2Int`, `Vector3Int`, `Rect`, `RectInt` headings from Task 1)
- Test (temporary, not committed): `Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs`

**Interfaces:**
- Consumes: the six headings Task 1 created.
- Produces: none other tasks depend on - each type's recipe is self-contained.

- [ ] **Step 1: Write the six recipes into their headings**

Under `## Vector2` / `## Vector3` / `## Vector2Int` / `## Vector3Int`, document the literal `(x, y)` / `(x, y, z)` tuple syntax and this snippet shape (adjust type names/arity per heading):

```csharp
public static class UnityVectorParameterTypes
{
    [ParameterType("vector3", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)")]
    public static Vector3 ParseVector3(string raw)
    {
        var parts = raw.Trim('(', ')').Split(',');
        return new Vector3(
            float.Parse(parts[0], CultureInfo.InvariantCulture),
            float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
    }
}
```

- `Vector2`/`Vector2Int` drop the third group/component; `Vector2Int`/`Vector3Int` use `-?\d+` (no decimal point) and `int.Parse`, returning `Vector2Int`/`Vector3Int`.
- Document the example literal for each: `(1, 2)` for `Vector2`/`Vector2Int`, `(1, 2, 3)` for `Vector3`/`Vector3Int`, plus one negative-component example each (e.g. `(-1.5, 2, 0)`) to show negative positions are supported.

Under `## Rect` / `## RectInt`, document `(x, y, width, height)` - same pattern extended to four groups:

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

`RectInt` is the same shape with `-?\d+`/`int.Parse`. Example literal: `(0, 0, 100, 50)` as `(x, y, width, height)` - state explicitly in the doc text that this is position-plus-size, not two corner points, since that's the one ambiguity a reader could otherwise guess wrong.

- [ ] **Step 2: Write the scratch test proving each recipe is correct**

Create `Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs` with the six static parse methods exactly as published above, and one `[Test]` per type asserting both a positive and a negative-component literal, e.g.:

```csharp
[Test]
public void ParseVector3_PositiveAndNegativeComponents_ReturnsExpectedVector()
{
    Assert.AreEqual(new Vector3(1, 2, 3), ParseVector3("(1, 2, 3)"));
    Assert.AreEqual(new Vector3(-1.5f, 2f, 0f), ParseVector3("(-1.5, 2, 0)"));
}
```

Also assert the regex itself matches via `Regex.IsMatch(pattern, literal)` for each documented example, so a future edit to the pattern that stops matching the doc's own example is caught here, not by a reader.

- [ ] **Step 3: Run the scratch tests**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter UnityParameterTypeRecipeScratchTests`
Expected: all tests in the file PASS.

- [ ] **Step 4: Delete the scratch test file**

```bash
rm Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs
```

It only existed to prove the doc's code is correct before publishing it (Global Constraints: no new Pickle runtime/engine code ships) - the doc page itself is the deliverable.

- [ ] **Step 5: Commit**

```bash
git add docs/UNITY_PARAMETER_TYPES.md
git commit -m "docs: add Vector2/Vector3/Vector2Int/Vector3Int/Rect/RectInt parameter type recipes"
```

---

### Task 3: Quaternion (Euler-angle) recipe

**Files:**
- Modify: `docs/UNITY_PARAMETER_TYPES.md` (fills the `Quaternion` heading from Task 1)
- Test (temporary, not committed): `Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs`

**Interfaces:**
- Consumes: the `Quaternion` heading Task 1 created.

- [ ] **Step 1: Write the recipe, with the Euler-angle callout**

Under `## Quaternion`, open with an explicit one-line callout: raw `(x, y, z, w)` quaternion components aren't something a person hand-writes in a feature file, so this recipe's literal is **Euler-angle degrees**, not raw quaternion fields - the one deliberate departure from "same tuple shape as `Vector3`" on this page. Then the snippet:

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

Example literal: `(0, 90, 0)` for a 90-degree yaw.

- [ ] **Step 2: Add the scratch test**

In the same (re-created if deleted) `Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs`, add `ParseQuaternion` and:

```csharp
[Test]
public void ParseQuaternion_EulerDegrees_ReturnsExpectedRotation()
{
    Assert.AreEqual(Quaternion.Euler(0, 90, 0), ParseQuaternion("(0, 90, 0)"));
}
```

- [ ] **Step 3: Run the scratch test**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter UnityParameterTypeRecipeScratchTests`
Expected: PASS.

- [ ] **Step 4: Delete the scratch test file**

```bash
rm Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs
```

- [ ] **Step 5: Commit**

```bash
git add docs/UNITY_PARAMETER_TYPES.md
git commit -m "docs: add the Quaternion (Euler-angle) parameter type recipe"
```

---

### Task 4: Color & Color32 (hex) recipes

**Files:**
- Modify: `docs/UNITY_PARAMETER_TYPES.md` (fills the `Color`, `Color32` headings from Task 1)
- Test (temporary, not committed): `Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs`

**Interfaces:**
- Consumes: the `Color`/`Color32` headings Task 1 created.

- [ ] **Step 1: Write the `Color` recipe**

Under `## Color`, document the `#RRGGBB` / `#RRGGBBAA` literal syntax and:

```csharp
[ParameterType("color", @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?")]
public static Color ParseColor(string raw)
{
    ColorUtility.TryParseHtmlString(raw, out var color);
    return color;
}
```

Document both example literals: `#FF0000` (6-digit, opaque) and `#FF0000FF` (8-digit, with alpha).

- [ ] **Step 2: Write the `Color32` recipe**

Under `## Color32`, document the same hex syntax, converting via `Color` first:

```csharp
[ParameterType("color32", @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?")]
public static Color32 ParseColor32(string raw)
{
    ColorUtility.TryParseHtmlString(raw, out var color);
    return color;
}
```

(`Color` has an implicit conversion to `Color32`, so the method body is identical to `ParseColor` apart from its declared return type - note this in the doc text so a reader isn't surprised the two bodies look the same.)

- [ ] **Step 3: Add the scratch tests**

Add `ParseColor`/`ParseColor32` to the scratch test file and:

```csharp
[Test]
public void ParseColor_SixDigitHex_ReturnsOpaqueColor()
{
    Assert.AreEqual(new Color(1f, 0f, 0f, 1f), ParseColor("#FF0000"));
}

[Test]
public void ParseColor_EightDigitHex_ReturnsColorWithAlpha()
{
    Assert.AreEqual(new Color(1f, 0f, 0f, 1f), ParseColor("#FF0000FF"));
    Assert.AreEqual(0f, ParseColor("#FF000000").a);
}
```

- [ ] **Step 4: Run the scratch tests**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter UnityParameterTypeRecipeScratchTests`
Expected: PASS.

- [ ] **Step 5: Delete the scratch test file**

```bash
rm Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs
```

- [ ] **Step 6: Commit**

```bash
git add docs/UNITY_PARAMETER_TYPES.md
git commit -m "docs: add the Color and Color32 (hex) parameter type recipes"
```

---

### Task 5: LayerMask recipe

**Files:**
- Modify: `docs/UNITY_PARAMETER_TYPES.md` (fills the `LayerMask` heading from Task 1)
- Test (temporary, not committed): `Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs`

**Interfaces:**
- Consumes: the `LayerMask` heading Task 1 created.

- [ ] **Step 1: Write the recipe**

Under `## LayerMask`, document the quoted, comma-separated layer-name literal syntax (`"Player"`, `"Player,Enemy"`) and:

```csharp
[ParameterType("layermask", "\"[A-Za-z0-9_ ]+(?:,[A-Za-z0-9_ ]+)*\"")]
public static LayerMask ParseLayerMask(string raw)
{
    var names = raw.Trim('"').Split(',');
    return LayerMask.GetMask(names);
}
```

Note in the doc text that `LayerMask.GetMask` already returns the bitwise OR of every named layer, so `"Player,Enemy"` resolves to both layers' bits set, not just the first name's.

- [ ] **Step 2: Add the scratch test**

The doc's example literals use illustrative project-specific names (`"Player"`, `"Enemy"`), but the verification itself must use layer names guaranteed to exist in any Unity project - `"Default"` and `"UI"` are built-in layers present from a fresh project, unlike `"Player"`/`"Enemy"`, which would silently resolve to an empty mask and make the OR-composition assertion meaningless:

```csharp
[Test]
public void ParseLayerMask_MultipleNames_ReturnsBitwiseOrOfBothLayers()
{
    var defaultOnly = ParseLayerMask("\"Default\"");
    var combined = ParseLayerMask("\"Default,UI\"");
    Assert.AreEqual(LayerMask.GetMask("Default"), defaultOnly.value);
    Assert.AreEqual(LayerMask.GetMask("Default", "UI"), combined.value);
    Assert.AreNotEqual(0, defaultOnly.value);
    Assert.AreNotEqual(defaultOnly.value, combined.value);
}
```

- [ ] **Step 3: Run the scratch test**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter UnityParameterTypeRecipeScratchTests`
Expected: PASS.

- [ ] **Step 4: Delete the scratch test file**

```bash
rm Tests/Editor/Discovery/UnityParameterTypeRecipeScratchTests.cs
```

- [ ] **Step 5: Commit**

```bash
git add docs/UNITY_PARAMETER_TYPES.md
git commit -m "docs: add the LayerMask parameter type recipe"
```

---

### Task 6: ADR 0035 and closing the board card

**Files:**
- Create: `docs/adr/0035-unity-parameter-type-recipes.md`
- Modify: `docs/adr/README.md` (new index row)
- Modify: `Pickle/boards/backlog/todo/add-unity-specific-cucumber-expression-parameter-types.md` (moved to `done/` by `dnj move`)

No new tests - this records what Tasks 1-5 already published and closes the board card.

- [ ] **Step 1: Write ADR 0035**

Follow the existing four-part format (`docs/adr/0015-custom-parameter-types.md`, `docs/adr/0021-anonymous-and-additional-numeric-parameter-types.md`). **Context**: the card's own Behaviour section - no universal literal syntax exists for a Unity value type, so ADR 0021 split this out of the built-ins. **Decision**: the full type/syntax table from the spec's Decisions section (ten types, tuple syntax for vector-shaped types, hex for colors, Euler degrees for `Quaternion`), published as `docs/UNITY_PARAMETER_TYPES.md`. **Consequences**: no new Pickle runtime code; a project copies and adapts a recipe rather than getting a built-in; `Uri` and asset/resource-loading were considered and explicitly excluded (state why, from the spec's Non-goals). **References**: this plan, the spec (`docs/superpowers/specs/2026-11-26-unity-parameter-types-design.md`), the board card.

- [ ] **Step 2: Add the index row**

In `docs/adr/README.md`'s table, after the `0034` row:

```
| [0035](0035-unity-parameter-type-recipes.md) | Unity value-type Cucumber Expression parameter type recipes | Accepted |
```

- [ ] **Step 3: Close out the board card**

Edit `Pickle/boards/backlog/todo/add-unity-specific-cucumber-expression-parameter-types.md`: resolve both bullets under `## Open Questions` with strikethrough + answer (the final type list, and the syntax decided per type/group), following the style of `Pickle/boards/backlog/done/support-registering-custom-cucumber-expression-parameter-types.md`. Add a `## Progress` section referencing this plan, the spec, and ADR 0035 - leave the PR link/number for whoever finishes this branch to fill in, since it doesn't exist yet.

Then:

```bash
dnj move add-unity-specific-cucumber-expression-parameter-types done
```

- [ ] **Step 4: Commit**

```bash
git add docs/adr/0035-unity-parameter-type-recipes.md docs/adr/README.md Pickle/boards/backlog/
git commit -m "docs: record ADR 0035 and close the Unity parameter type recipes card"
```
