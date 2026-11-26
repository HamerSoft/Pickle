# Unity Parameter Types As Built-ins Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make `{vector2}`, `{vector3}`, `{vector2int}`, `{vector3int}`, `{quaternion}`, `{color}`, `{color32}`, `{rect}`, `{rectint}`, and `{layermask}` work with zero setup in any Pickle project, exactly like `{int}` does - converting via the same syntax already published in `docs/UNITY_PARAMETER_TYPES.md`, with registering any of the ten names yourself now a loud "built-in, cannot be registered" error.

**Architecture:** `StepPatternCompiler.BuiltInParameterType` gains an optional `Func<string, object>` converter (null for the eight existing built-ins, which keep converting via `Convert.ChangeType` exactly as today). `BuiltInParameterTypeRegistry`'s constructor gains ten new entries with real converters, and `_builtInNames` gains their ten names so `Register` rejects them exactly like `int`/`float` are rejected today. `TryGetConverter` is extended to also check `_parameterTypes` for a built-in with a non-null converter. `ArgumentExtractor.Convert` needs no change at all - it already calls `StepPatternCompiler.TryGetConverter` unconditionally for any named parameter type.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), NUnit, `UnityEngine` types (`Vector2`/`Vector3`/`Vector2Int`/`Vector3Int`/`Quaternion`/`Color`/`Color32`/`Rect`/`RectInt`/`LayerMask`).

**Spec:** `docs/superpowers/specs/2026-11-26-unity-parameter-types-as-builtins-design.md`

## Global Constraints

- Only `Editor/Parsing/StepPatternCompiler.cs` changes engine-side - `ArgumentExtractor.cs` is untouched; its `TryGetConverter` call already works for any name.
- Every converter body and regex is copied verbatim from `Samples~/UnityParameterTypes/UnityParameterTypes.cs` (same `CultureInfo.InvariantCulture` parsing, same `LayerMask` name-trimming fix) - not re-derived.
- `UseForSnippets` is `false` for all ten, matching every non-primitive built-in ADR 0021 added.
- Registering any of the ten names via `[ParameterType]` or `ParameterTypes.Register<T>` must throw `PickleParameterTypeConflictException` with the existing built-in message ("'{name}' is a built-in Cucumber Expression parameter type and cannot be registered.") - achieved automatically by adding the name to `_builtInNames`, no new code path.
- Verify every task's tests against **both** a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001 - this changes real conversion behavior, unlike ADR 0035/0036's documentation-only changes, which explicitly waived this.
- `Samples~/UnityParameterTypes` is fully subsumed by this change (every name it registered is now built-in) and must be removed, not patched - its `[InitializeOnLoadMethod]` calling `ParameterTypes.Register<Vector3>("vector3", ...)` etc. would throw `PickleParameterTypeConflictException` on every Editor load once "vector3" etc. are built-in names.

## Review Focus

- **`LayerMask`'s name-trimming fix must carry over exactly** - a space after the comma (`"Default, UI"`) must still resolve to the OR of both layers, not silently drop one, the same bug Task 5/the final review of ADR 0035 already caught once. Owned by Task 2.
- **Negative numbers in every tuple type must still parse** (`(-1.5, 2, 0)` for `Vector3`, etc.) - the regexes are copied verbatim, but a copy error here would silently reject half of all realistic literals. Owned by Task 1/2.
- **A consumer with an existing custom registration under one of these ten names must get the *built-in* conflict message, not the generic "different pattern already registered" one** - confirms these behave as true built-ins, not merely always-present custom types. Owned by Task 1.
- **The now-redundant `Samples~/UnityParameterTypes` sample must actually be removed from `package.json` and disk, not just left with a stale note** - an un-removed sample would throw on import once these names are built-in. Owned by Task 4.
- **The real `ArgumentExtractor` conversion path, not just the registry in isolation, must work end-to-end** - a `[Given]` pattern using `{vector3}`/`{color}`/`{layermask}` compiled and run through the actual pipeline, not only `StepPatternCompiler.TryGetConverter` checked directly. Owned by Task 3.

---

### Task 1: `BuiltInParameterType` gains a converter slot; prove it with `{vector3}`

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs`
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`

**Interfaces:**
- Produces: `BuiltInParameterType`'s constructor gains a fifth, optional parameter `Func<string, object> converter = null`, exposed as a new `Converter` property. `BuiltInParameterTypeRegistry.TryGetConverter` now also returns a built-in's `Converter` when non-null. Task 2 adds nine more entries using this same constructor shape.

- [ ] **Step 1: Write the failing tests**

In `StepPatternCompilerTests.cs`:

```csharp
[Test]
public void CompileStep_Vector3Parameter_CompilesAndCaptures()
{
    var compiled = StepPatternCompiler.CompileStep("the player moves to {vector3}");
    var match = compiled.Regex.Match("the player moves to (1, 2, 3)");
    Assert.IsTrue(match.Success);
    Assert.AreEqual("(1, 2, 3)", match.Groups[1].Value);
}

[Test]
public void TryGetConverter_Vector3_ConvertsPositiveAndNegativeComponents()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector3", out var converter));
    Assert.AreEqual(new UnityEngine.Vector3(1, 2, 3), converter("(1, 2, 3)"));
    Assert.AreEqual(new UnityEngine.Vector3(-1.5f, 2f, 0f), converter("(-1.5, 2, 0)"));
}

[Test]
public void Register_Vector3_ThrowsTheBuiltInMessage()
{
    var ex = Assert.Throws<PickleParameterTypeConflictException>(() =>
        StepPatternCompiler.Register("vector3", @"\d+", raw => raw, new object()));
    Assert.That(ex.Message, Does.Contain("built-in"));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter StepPatternCompilerTests`
Expected: the three new tests FAIL (`vector3` is an undefined parameter type / `TryGetConverter` returns `false` / `Register` does not throw) - every other test in the file still passes.

- [ ] **Step 3: Implement the converter slot and the `vector3` entry**

In `BuiltInParameterType`, add the fifth constructor parameter and `Converter` property as described in Interfaces above.

In `BuiltInParameterTypeRegistry`, add a `using UnityEngine;` and `using System.Globalization;`, then one new private static method and one new `_parameterTypes` entry plus one new `_builtInNames` entry:

```csharp
private static object ParseVector3(string raw)
{
    var parts = raw.Trim('(', ')').Split(',');
    return new Vector3(
        float.Parse(parts[0], CultureInfo.InvariantCulture),
        float.Parse(parts[1], CultureInfo.InvariantCulture),
        float.Parse(parts[2], CultureInfo.InvariantCulture));
}
```

```csharp
new BuiltInParameterType("vector3", new[] { @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)" }, typeof(Vector3), useForSnippets: false, converter: ParseVector3),
```

add `"vector3"` to `_builtInNames`.

In `TryGetConverter`, after the existing `_custom` check and before returning `false`:

```csharp
var builtIn = _parameterTypes.OfType<BuiltInParameterType>().FirstOrDefault(t => t.Name == name && t.Converter != null);
if (builtIn != null)
{
    converter = builtIn.Converter;
    return true;
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter StepPatternCompilerTests`
Expected: all tests in the file PASS, including the three new ones.

- [ ] **Step 5: Run the same tests against CoreCLR**

Run: `unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter StepPatternCompilerTests`
Expected: PASS, same as Mono.

- [ ] **Step 6: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs
git commit -m "feat: give BuiltInParameterType a converter slot; add {vector3} as the first true built-in Unity type"
```

---

### Task 2: Add the remaining nine Unity built-ins

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs`
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`

**Interfaces:**
- Consumes: the `BuiltInParameterType(name, regexStrings, type, useForSnippets, converter)` shape and the `ParseVector3`-style private static method pattern from Task 1.

- [ ] **Step 1: Write the failing tests**

Add `using UnityEngine;` to `StepPatternCompilerTests.cs`'s usings (Task 1's own new test fully
qualified `UnityEngine.Vector3` to avoid needing this; these do not). One
`TryGetConverter_<Type>_Converts...` test per remaining type (mirroring Task 1's
`TryGetConverter_Vector3_...` shape), using the exact literals and expected values from
`docs/UNITY_PARAMETER_TYPES.md`:

```csharp
[Test]
public void TryGetConverter_Vector2_ConvertsPositiveAndNegativeComponents()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector2", out var converter));
    Assert.AreEqual(new Vector2(1, 2), converter("(1, 2)"));
    Assert.AreEqual(new Vector2(-1.5f, 2f), converter("(-1.5, 2)"));
}

[Test]
public void TryGetConverter_Vector2Int_ConvertsPositiveAndNegativeComponents()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector2int", out var converter));
    Assert.AreEqual(new Vector2Int(1, 2), converter("(1, 2)"));
    Assert.AreEqual(new Vector2Int(-1, 2), converter("(-1, 2)"));
}

[Test]
public void TryGetConverter_Vector3Int_ConvertsPositiveAndNegativeComponents()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector3int", out var converter));
    Assert.AreEqual(new Vector3Int(1, 2, 3), converter("(1, 2, 3)"));
    Assert.AreEqual(new Vector3Int(-1, 2, 0), converter("(-1, 2, 0)"));
}

[Test]
public void TryGetConverter_Quaternion_ConvertsEulerDegrees()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("quaternion", out var converter));
    Assert.AreEqual(Quaternion.Euler(0, 90, 0), converter("(0, 90, 0)"));
}

[Test]
public void TryGetConverter_Color_ConvertsSixAndEightDigitHex()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("color", out var converter));
    Assert.AreEqual(new Color(1f, 0f, 0f, 1f), converter("#FF0000"));
    Assert.AreEqual(0f, ((Color)converter("#FF000000")).a);
}

[Test]
public void TryGetConverter_Color32_ConvertsSixDigitHex()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("color32", out var converter));
    Color32 expected = new Color(1f, 0f, 0f, 1f);
    Assert.AreEqual(expected, (Color32)converter("#FF0000"));
}

[Test]
public void TryGetConverter_Rect_ConvertsPositionPlusSize()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("rect", out var converter));
    Assert.AreEqual(new Rect(0, 0, 100, 50), converter("(0, 0, 100, 50)"));
}

[Test]
public void TryGetConverter_RectInt_ConvertsPositionPlusSize()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("rectint", out var converter));
    Assert.AreEqual(new RectInt(0, 0, 100, 50), converter("(0, 0, 100, 50)"));
}

[Test]
public void TryGetConverter_LayerMask_TrimsSpaceAfterCommaAndReturnsBitwiseOr()
{
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("layermask", out var converter));
    var defaultOnly = (LayerMask)converter("\"Default\"");
    var combined = (LayerMask)converter("\"Default, UI\"");
    Assert.AreEqual(LayerMask.GetMask("Default", "UI"), combined.value);
    Assert.AreNotEqual(0, defaultOnly.value);
    Assert.AreNotEqual(defaultOnly.value, combined.value);
}
```

Extend the existing `Register_ABuiltInName_Throws` test's `[TestCase]` list with the nine new names (`"vector2"`, `"vector2int"`, `"vector3int"`, `"quaternion"`, `"color"`, `"color32"`, `"rect"`, `"rectint"`, `"layermask"`) alongside Task 1's already-covered `"vector3"`.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter StepPatternCompilerTests`
Expected: all the new tests FAIL; everything from Task 1 still passes.

- [ ] **Step 3: Implement the remaining nine entries**

Add one private static `Parse<Type>` method and one `_parameterTypes`/`_builtInNames` entry per type, copying the exact regex and body from `Samples~/UnityParameterTypes/UnityParameterTypes.cs` (the `LayerMask` one must include the `.Select(n => n.Trim())` fix - add `using System.Linq;` if not already present from elsewhere in the file).

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter StepPatternCompilerTests`
Expected: all tests in the file PASS.

- [ ] **Step 5: Run the same tests against CoreCLR**

Run: `unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter StepPatternCompilerTests`
Expected: PASS, same as Mono.

- [ ] **Step 6: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs
git commit -m "feat: add the remaining nine Unity value types as true built-in parameter types"
```

---

### Task 3: End-to-end verification through the real `ArgumentExtractor` path, both runtimes

**Files:**
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs`

**Interfaces:**
- Consumes: nothing new - exercises the already-existing `ArgumentExtractor`/`StepPatternCompiler` public surface with a real compiled step pattern, the same way existing tests in this file already do for custom types.

No production code changes in this task - it proves Task 1/2's registry-level work is actually reachable through the real conversion pipeline a `[Given]` method goes through, not only through `StepPatternCompiler.TryGetConverter` checked directly.

- [ ] **Step 1: Write the failing tests**

This file already has the exact shape needed - `FakeSteps.GivenHue`/`GivenThrowingColor` plus a
`new StepBinding(new Regex(pattern), methodInfo, new[] { "parameterTypeName" })` construction
(see the existing `Extract_...Hue...`/`Extract_...ThrowingColor...` tests). Add three `FakeSteps`
methods and three tests following that exact pattern:

In `FakeSteps`, alongside `GivenHue`/`GivenThrowingColor`:

```csharp
public void GivenVector3(Vector3 position) { }
public void GivenColor(Color color) { }
public void GivenLayerMask(LayerMask mask) { }
```

New tests (add `using UnityEngine;` to this file's usings):

```csharp
[Test]
public void Extract_Vector3BuiltIn_ConvertsThroughTheRealPipeline()
{
    var binding = new StepBinding(new Regex(@"the player moves to (\(1, 2, 3\))"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenVector3)), new[] { "vector3" });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player moves to (1, 2, 3)", null, null));
    Assert.AreEqual(new Vector3(1, 2, 3), args[0]);
}

[Test]
public void Extract_ColorBuiltIn_ConvertsThroughTheRealPipeline()
{
    var binding = new StepBinding(new Regex(@"the light turns (#FF0000)"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenColor)), new[] { "color" });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns #FF0000", null, null));
    Assert.AreEqual(new Color(1f, 0f, 0f, 1f), args[0]);
}

[Test]
public void Extract_LayerMaskBuiltIn_ConvertsThroughTheRealPipeline()
{
    var binding = new StepBinding(new Regex("the raycast hits layer (\"Default, UI\")"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenLayerMask)), new[] { "layermask" });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the raycast hits layer \"Default, UI\"", null, null));
    Assert.AreEqual(LayerMask.GetMask("Default", "UI"), ((LayerMask)args[0]).value);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter ArgumentExtractorTests`
Expected: the three new tests FAIL (compile error if `FakeSteps` doesn't yet have the three methods, otherwise a conversion/assertion failure) - every other test in the file still passes.

- [ ] **Step 3: Confirm they pass with no further production code changes**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter ArgumentExtractorTests`
Expected: PASS. If a test still fails here, Task 1/2's production code has a real gap - use systematic-debugging, don't patch the test to hide it.

- [ ] **Step 4: Run the full suite on both runtimes**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode` (no filter)
Expected: every test passes, no regressions.

Run: `unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode` (no filter)
Expected: every test passes, no regressions.

- [ ] **Step 5: Commit**

```bash
git add Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "test: verify the ten Unity built-in parameter types through the real ArgumentExtractor path"
```

---

### Task 4: Remove the now-subsumed sample; repurpose the docs page

**Files:**
- Delete: `Samples~/UnityParameterTypes/` (both files and their `.meta`s)
- Modify: `package.json` (remove the `UnityParameterTypes` sample entry)
- Modify: `docs/UNITY_PARAMETER_TYPES.md` (rewritten as a built-in reference, not a copy-paste recipe page)
- Modify: `README.md` (update the Documentation bullet's description if it still says "recipes")

No new tests - this is removing now-dead content and rewriting documentation to match what Tasks 1-3 actually shipped.

- [ ] **Step 1: Delete the sample**

```bash
git rm -r Samples~/UnityParameterTypes
```

- [ ] **Step 2: Remove its `package.json` entry**

Delete the `"Unity Parameter Types"` object from the `samples` array, keeping the `"Sphere Demo"` entry and valid JSON (watch the trailing comma).

- [ ] **Step 3: Rewrite `docs/UNITY_PARAMETER_TYPES.md`**

Keep the per-type sections (each type's literal syntax and the one-line "why", e.g. the `Quaternion`-as-Euler callout) since that reasoning is still the reference for what each built-in actually does - but strip every "copy this into your test assembly" / "`[ParameterType]` registration" framing and code block showing the attribute, since these are no longer something a consumer registers at all. Open with a short paragraph: these ten are Pickle built-ins (link to the new ADR from Task 5), work with zero setup, and are listed here because their syntax isn't as self-evident as `{int}`'s.

- [ ] **Step 4: Update README's Documentation bullet**

Change the wording from "copy-paste `[ParameterType]` recipes" to something reflecting these are now built-in, e.g. "reference for Pickle's built-in Unity value-type parameters (`Vector3`, `Color`, `Quaternion`, ...)".

- [ ] **Step 5: Verify**

Run: `grep -c "ParameterType\]" docs/UNITY_PARAMETER_TYPES.md`
Expected: `0` (no attribute-registration framing left)

Run: `test -d Samples~/UnityParameterTypes && echo EXISTS || echo GONE`
Expected: `GONE`

- [ ] **Step 6: Commit**

```bash
git add -A Samples~/UnityParameterTypes package.json docs/UNITY_PARAMETER_TYPES.md README.md
git commit -m "docs: remove the now-subsumed Unity parameter types sample; document them as built-ins"
```

---

### Task 5: ADR, index, architecture doc, and closing the board card

**Files:**
- Create: `docs/adr/0037-unity-value-types-as-built-in-parameter-types.md`
- Modify: `docs/adr/README.md` (new index row; update 0021/0035/0036's Status to show supersession)
- Modify: `docs/ARCHITECTURE.md` (if it lists the built-in parameter types anywhere - check first)
- Modify: `Pickle/boards/backlog/done/add-unity-specific-cucumber-expression-parameter-types.md` (new Progress entry)

No new tests - this records what Tasks 1-4 already shipped.

- [ ] **Step 1: Write ADR 0037**

Follow the four-part format. **Context**: the reporter's decision that zero-setup matters more than per-project syntax override, and the structural finding that a built-in couldn't carry a converter before this change. **Decision**: the engine change from Tasks 1-2 (converter slot on `BuiltInParameterType`, ten new entries, `_builtInNames` additions) and the removal from Task 4. **Consequences**: these ten names are now permanently reserved and un-overridable, exactly like `{int}`; a project wanting different syntax must use a different name (e.g. `{myvector3}`) via its own `[ParameterType]`; `Samples~/UnityParameterTypes` no longer exists. **References**: this plan, the spec (`docs/superpowers/specs/2026-11-26-unity-parameter-types-as-builtins-design.md`), ADR 0021/0035/0036.

- [ ] **Step 2: Update `docs/adr/README.md`**

Add the new row after 0036. Update 0021's and 0035's Status cells to `Partially superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md)` (their numeric-built-in and syntax-choice reasoning both stand; only the "not built-in" conclusion is superseded). Update 0036's Status cell to `Superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md)` (its entire premise - that this stays opt-in - no longer holds).

- [ ] **Step 3: Check and update `docs/ARCHITECTURE.md`**

Read its Discovery/parameter-type section first; if it enumerates the built-in parameter types or references ADR 0021/0035/0036, add a short bullet for the ten new built-ins pointing at ADR 0037. If it doesn't enumerate individual built-ins at that level of detail, leave it unchanged and note that in the commit.

- [ ] **Step 4: Add a Progress entry to the board card**

Append to `Pickle/boards/backlog/done/add-unity-specific-cucumber-expression-parameter-types.md`'s `## Progress` section: the ten types are now true built-ins (not a sample, not copy-paste recipes), with the sample removed, referencing ADR 0037.

- [ ] **Step 5: Commit**

```bash
git add docs/adr/0037-unity-value-types-as-built-in-parameter-types.md docs/adr/README.md docs/ARCHITECTURE.md Pickle/boards/backlog/
git commit -m "docs: record ADR 0037 - Unity value types are now true built-in parameter types"
```

- [ ] **Step 6: Push**

```bash
git push
```
