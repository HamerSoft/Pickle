# Group 2 - Parameter Types and Table Conversion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close all five `group-2-parameter-types-and-table-conversion` backlog cards in one branch/PR: auto-convert `enum`/`Nullable<T>`/`Guid` step arguments and table cells, add the `{}` anonymous and `{long}`/`{double}`/`{byte}` built-in Cucumber Expression parameter types, let a step method's trailing parameter be a typed class or `List<T>` auto-bound from the step's data table, and add `PickleDataTable` diff/assertion helpers that throw a readable Cucumber-style diff on mismatch.

**Architecture:** A new internal `ValueCoercion.ChangeType(string, Type)` helper centralizes enum/`Nullable<T>`/`Guid` coercion and replaces the shared `Convert.ChangeType` fallback already used identically by `ArgumentExtractor.Convert` and `DataTableConverter.AssignCell` (one-line swap at each site, zero change to either's existing exception handling). `StepPatternCompiler`'s built-in registry gains four entries (`""`, `long`, `double`, `byte`). `ArgumentExtractor.Extract`'s existing trailing-parameter `if`/`else if` chain gains a third branch that reflectively calls `DataTableConverter.ToList<T>`/`ToObject<T>` (ADR 0018) when the trailing parameter is a bindable class/`List<T>` and the step has a table. A new `DataTableAssert` type reuses `DataTableConverter`'s column-matching helpers (widened to `internal`) to diff an expected table against an actual one or against real typed data.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Parsing`/`Editor.Discovery` namespaces, vendored `CucumberExpressions.dll`.

**Spec:** `docs/superpowers/specs/2026-11-24-group-2-parameter-types-and-table-conversion-design.md`

## Global Constraints

- `ValueCoercion.ChangeType` only replaces the *raw-text, no-registered-converter* fallback in `ArgumentExtractor.Convert` and `DataTableConverter.AssignCell` - the other `Convert.ChangeType` call in each (coercing an already-invoked custom converter's *result*) is untouched.
- A bad enum value or malformed `Guid` throws `FormatException` from `ValueCoercion.ChangeType` - never a new exception type - so it is caught for free by both call sites' existing `catch (... InvalidCastException or FormatException or OverflowException ...)` clauses.
- Every new built-in parameter type (`""`, `long`, `double`, `byte`) is registered with `UseForSnippets: false`, so `MissingStepSnippetGenerator`'s existing suggestions for numeric/any-text literals are unchanged.
- Automatic data-table binding in `ArgumentExtractor.Extract` only activates when `step.Table != null` **and** the trailing parameter type is neither `PickleDataTable`, `string`, nor `object`, and is either a closed `List<T>` or a non-abstract class with a public parameterless constructor - every other trailing-parameter case (including a bare value type/enum with a table present) keeps today's exact behavior.
- Automatic binding reuses `DataTableConverter.ToList<T>`/`ToObject<T>` via reflection (`MakeGenericMethod` + `Invoke`) - no new conversion logic duplicated in `ArgumentExtractor`. A `PickleDataTableConversionException` from the underlying call surfaces to the caller unwrapped and unchanged (via `ExceptionDispatchInfo`), not re-wrapped into a generic mismatch message.
- `DataTableAssert` lives in its own file (`Editor/Discovery/DataTableAssert.cs`), separate from `DataTableConverter.cs`; it calls `DataTableConverter.Normalize`/`PropertiesByNormalizedName<T>`, widened from `private` to `internal` (the only visibility change to `DataTableConverter.cs`).
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.
- New test fixture type names must be unique across the whole `HamerSoft.Pickle.Tests.Editor.Discovery` namespace (shared by `ArgumentExtractorTests.cs`, `DataTableConverterTests.cs`, and this plan's new `DataTableAssertTests.cs`/`ValueCoercionTests.cs`) - do not reuse `Hue`, `InventoryItem`, `ItemWithOverride`, `Settings`, `StructItem`, `StructSettings`, `ItemWithIndexer`, `Shade`, `ShadedItem`, all already declared there.

## Review Focus

- **A bad enum value used as a trailing `List<T>`/`ToObject<T>` table cell** (Task 1/3 overlap) must still throw `PickleDataTableConversionException` naming the row/column (not a raw `FormatException` escaping past `AssignCell`'s own catch). Owned by Task 3.
- **`Nullable<T>` with an empty string must become `null`, not throw** - easy to get backwards since `Convert.ChangeType` today throws for `Nullable<T>` regardless of emptiness. Owned by Task 1 (unit) and Task 3 (table-cell integration, since a blank cell is the realistic way an empty string reaches this path - a Cucumber Expression capture can't match empty text).
- **A trailing value-type parameter (plain `int`, or a bare `enum`) with a table present** must keep today's "captured N but declares M" mismatch, not silently start auto-binding (`int`/`enum` are never `IsClass`). Owned by Task 6, as a regression test alongside the new auto-bind tests.
- **`{}`'s registered name must be the exact empty string `""`**, confirmed directly against the vendored library (not assumed) - a wrong name (e.g. `"anonymous"`) would leave `{}` throwing `UndefinedParameterTypeException` exactly as before, silently not fixing the card. Owned by Task 4.
- **A `List<T>` trailing parameter whose `T` has no public parameterless constructor** must throw a clearly-worded `PickleStepArgumentMismatchException` naming `T`, not an unhandled reflection `ArgumentException` (`MakeGenericMethod`'s constraint-violation exception) escaping past `ArgumentExtractor.Extract`. Owned by Task 6.

---

### Task 1: `ValueCoercion` - shared enum/`Nullable<T>`/`Guid` coercion

**Files:**
- Create: `Editor/Discovery/ValueCoercion.cs`
- Test: `Tests/Editor/Discovery/ValueCoercionTests.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `internal static class ValueCoercion` with `public static object ChangeType(string raw, Type target)` - Tasks 2 and 3 call this directly.

- [ ] **Step 1: Write the failing tests**

```csharp
using System;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    enum Season { Spring, Summer, Autumn, Winter }

    public class ValueCoercionTests
    {
        [Test]
        public void ChangeType_EnumValue_IsCaseInsensitive()
        {
            Assert.AreEqual(Season.Summer, ValueCoercion.ChangeType("SUMMER", typeof(Season)));
        }

        [Test]
        public void ChangeType_EnumValue_NoMatch_ThrowsFormatExceptionNamingValidValues()
        {
            var ex = Assert.Throws<FormatException>(() => ValueCoercion.ChangeType("Blizzard", typeof(Season)));
            StringAssert.Contains("Blizzard", ex.Message);
            StringAssert.Contains("Spring, Summer, Autumn, Winter", ex.Message);
        }

        [Test]
        public void ChangeType_NullableInt_NonEmptyValue_ConvertsToTheUnderlyingType()
        {
            Assert.AreEqual(42, ValueCoercion.ChangeType("42", typeof(int?)));
        }

        [Test]
        public void ChangeType_NullableInt_EmptyValue_ReturnsNull()
        {
            Assert.IsNull(ValueCoercion.ChangeType("", typeof(int?)));
        }

        [Test]
        public void ChangeType_NullableEnum_UsesEnumParsing()
        {
            Assert.AreEqual(Season.Winter, ValueCoercion.ChangeType("winter", typeof(Season?)));
        }

        [Test]
        public void ChangeType_Guid_ParsesTheValue()
        {
            Assert.AreEqual(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6"),
                ValueCoercion.ChangeType("3fa85f64-5717-4562-b3fc-2c963f66afa6", typeof(Guid)));
        }

        [Test]
        public void ChangeType_Guid_InvalidValue_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => ValueCoercion.ChangeType("not-a-guid", typeof(Guid)));
        }

        [Test]
        public void ChangeType_AnUnrelatedType_FallsBackToConvertChangeType()
        {
            Assert.AreEqual(42, ValueCoercion.ChangeType("42", typeof(int)));
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "ValueCoercionTests"`
Expected: FAIL to compile (`ValueCoercion` doesn't exist yet).

- [ ] **Step 3: Implement `Editor/Discovery/ValueCoercion.cs`**

```csharp
using System;
using System.Globalization;
using System.Linq;

namespace HamerSoft.Pickle.Editor.Discovery
{
    internal static class ValueCoercion
    {
        public static object ChangeType(string raw, Type target)
        {
            var underlying = Nullable.GetUnderlyingType(target);
            if (underlying != null)
                return string.IsNullOrEmpty(raw) ? null : ChangeType(raw, underlying);

            if (target.IsEnum)
                return ParseEnum(raw, target);

            if (target == typeof(Guid))
                return Guid.Parse(raw);

            return Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);
        }

        private static object ParseEnum(string raw, Type enumType)
        {
            // body: case-insensitive match against Enum.GetNames(enumType); on no match, throw
            // FormatException naming raw, enumType.Name, and string.Join(", ", Enum.GetNames(enumType)).
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors (Mono, then CoreCLR per Global Constraints).
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ValueCoercion.cs Tests/Editor/Discovery/ValueCoercionTests.cs
git commit -m "feat: add ValueCoercion for enum/Nullable<T>/Guid string conversion"
```

---

### Task 2: Wire `ArgumentExtractor`'s fallback conversion to `ValueCoercion`

**Files:**
- Modify: `Editor/Discovery/ArgumentExtractor.cs` (`Convert`'s final line only)
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs`

**Interfaces:**
- Consumes: `ValueCoercion.ChangeType(string, Type)` (Task 1).
- Produces: no new public surface - `ArgumentExtractor.Convert`'s fallback behavior changes per Global Constraints.

- [ ] **Step 1: Write the failing tests**

Add to `ArgumentExtractorTests.cs`, namespace level (new, unique names):

```csharp
enum DoorState { Open, Closed, Locked }
```

Add to `FakeSteps`:

```csharp
public void GivenDoorState(DoorState state) { }
public void GivenOptionalAge(int? age) { }
public void GivenTicketId(Guid id) { }
```

```csharp
[Test]
public void Extract_EnumParameter_WithNoRegisteredConverter_IsCaseInsensitivelyConverted()
{
    var binding = MakeBinding(@"^the door is (.*)$", nameof(FakeSteps.GivenDoorState));
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the door is open", null, null));
    Assert.AreEqual(DoorState.Open, args[0]);
}

[Test]
public void Extract_EnumParameter_WithAnInvalidValue_ThrowsNamingTheValidValues()
{
    var binding = MakeBinding(@"^the door is (.*)$", nameof(FakeSteps.GivenDoorState));
    var ex = Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "the door is jammed", null, null)));
    StringAssert.Contains("Open, Closed, Locked", ex.Message);
}

[Test]
public void Extract_NullableIntParameter_WithNoRegisteredConverter_IsConverted()
{
    var binding = MakeBinding(@"^the age is (\d+)$", nameof(FakeSteps.GivenOptionalAge));
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the age is 42", null, null));
    Assert.AreEqual(42, args[0]);
}

[Test]
public void Extract_GuidParameter_WithNoRegisteredConverter_IsConverted()
{
    var binding = MakeBinding(@"^the ticket id is (.*)$", nameof(FakeSteps.GivenTicketId));
    var args = ArgumentExtractor.Extract(binding,
        new PickleStep("Given", "the ticket id is 3fa85f64-5717-4562-b3fc-2c963f66afa6", null, null));
    Assert.AreEqual(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6"), args[0]);
}
```

Add `using System;` to the test file if not already present (for `Guid`).

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Extract_EnumParameter_WithNoRegisteredConverter_IsCaseInsensitivelyConverted|Extract_EnumParameter_WithAnInvalidValue_ThrowsNamingTheValidValues|Extract_NullableIntParameter_WithNoRegisteredConverter_IsConverted|Extract_GuidParameter_WithNoRegisteredConverter_IsConverted"`
Expected: FAIL (the enum/`Guid` ones throw/return wrong; the `Nullable<int>` one throws `PickleStepArgumentMismatchException` from the current `Convert.ChangeType`-can't-handle-`Nullable<T>` behavior).

- [ ] **Step 3: Swap `ArgumentExtractor.Convert`'s final fallback**

In `Editor/Discovery/ArgumentExtractor.cs`, change the method's last line from
`return System.Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);` to
`return ValueCoercion.ChangeType(raw, target);` - the surrounding `try`/`catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)` stays exactly as-is (Guid.Parse/the new enum branch both throw `FormatException`, already caught). No `using` changes needed (`ValueCoercion` is in the same namespace).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `ArgumentExtractorTests` fixture with no filter to confirm no regression.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ArgumentExtractor.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "feat: ArgumentExtractor auto-converts enum/Nullable<T>/Guid step arguments"
```

---

### Task 3: Wire `DataTableConverter`'s fallback conversion to `ValueCoercion`

**Files:**
- Modify: `Editor/Discovery/DataTableConverter.cs` (`AssignCell`'s `else` branch only)
- Test: `Tests/Editor/Discovery/DataTableConverterTests.cs`

**Interfaces:**
- Consumes: `ValueCoercion.ChangeType(string, Type)` (Task 1).
- Produces: no new public surface - `AssignCell`'s no-registered-converter fallback changes per Global Constraints.

- [ ] **Step 1: Write the failing tests**

Append to `DataTableConverterTests.cs` (new, unique names - do not reuse `Shade`/`ShadedItem`):

```csharp
enum CrateHue { Ruby, Sapphire }

class CrateLabel
{
    public CrateHue Hue { get; set; }
}

class StockLine
{
    public int? Count { get; set; }
}

class AssetRow
{
    public Guid Id { get; set; }
}

public class DataTableConverterBuiltInConversionTests
{
    [Test]
    public void ToList_EnumColumn_WithNoRegisteredConverter_IsCaseInsensitivelyConverted()
    {
        var table = new PickleDataTable(new[] { new[] { "hue" }, new[] { "ruby" } });
        Assert.AreEqual(CrateHue.Ruby, table.ToList<CrateLabel>()[0].Hue);
    }

    [Test]
    public void ToList_NullableIntColumn_AnEmptyCell_ResultsInNull()
    {
        var table = new PickleDataTable(new[] { new[] { "count" }, new[] { "" } });
        Assert.IsNull(table.ToList<StockLine>()[0].Count);
    }

    [Test]
    public void ToList_GuidColumn_IsConverted()
    {
        var table = new PickleDataTable(new[] { new[] { "id" }, new[] { "3fa85f64-5717-4562-b3fc-2c963f66afa6" } });
        Assert.AreEqual(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6"), table.ToList<AssetRow>()[0].Id);
    }

    [Test]
    public void ToList_AnInvalidEnumCell_ThrowsPickleDataTableConversionExceptionNamingTheRowAndColumn()
    {
        var table = new PickleDataTable(new[] { new[] { "hue" }, new[] { "ultraviolet" } });
        var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<CrateLabel>());
        StringAssert.Contains("row 1", ex.Message.ToLowerInvariant());
        StringAssert.Contains("hue", ex.Message.ToLowerInvariant());
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "DataTableConverterBuiltInConversionTests"`
Expected: FAIL (enum/`Nullable<int>`/`Guid` cells all throw `PickleDataTableConversionException` from today's bare `Convert.ChangeType`).

- [ ] **Step 3: Swap `DataTableConverter.AssignCell`'s fallback**

In `Editor/Discovery/DataTableConverter.cs`, in `AssignCell`'s `else` branch (the no-registered-converter path), change `value = Convert.ChangeType(raw, property.PropertyType, CultureInfo.InvariantCulture);` to `value = ValueCoercion.ChangeType(raw, property.PropertyType);` - the surrounding `catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)` stays exactly as-is.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `DataTableConverterTests` fixture with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/DataTableConverter.cs Tests/Editor/Discovery/DataTableConverterTests.cs
git commit -m "feat: DataTableConverter auto-converts enum/Nullable<T>/Guid table cells"
```

---

### Task 4: The `{}` anonymous built-in parameter type

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs` (`BuiltInParameterTypeRegistry`'s `_parameterTypes`/`_builtInNames` only)
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs` (`QuotedFixtureSteps` fixture)

**Interfaces:**
- Consumes: `CucumberExpressions.ParameterTypeConstants.AnonymousParameterRegex` (vendored, confirmed `.*`).
- Produces: `StepPatternCompiler.Registry.LookupByTypeName("")` returns a built-in `object`-typed, `UseForSnippets: false` parameter type; `{}` compiles and matches in a Cucumber Expression.

- [ ] **Step 1: Write the failing tests**

In `StepPatternCompilerTests.cs`, extend the existing `Register_ABuiltInName_Throws` test's cases with one more:

```csharp
[TestCase("")]
```

(alongside the existing `"int"`/`"float"`/`"word"`/`"string"` cases.)

Add:

```csharp
[Test]
public void CompileStep_AnonymousParameter_MatchesAnyText()
{
    var compiled = StepPatternCompiler.CompileStep("I have {} things");
    CollectionAssert.AreEqual(new[] { "" }, compiled.ParameterTypeNames);
    var match = compiled.Regex.Match("I have anything at all things");
    Assert.IsTrue(match.Success);
    Assert.AreEqual("anything at all", match.Groups[1].Value);
}

[Test]
public void Registry_AnonymousParameterType_IsObjectTypedAndNotUsedForSnippets()
{
    var anonymous = StepPatternCompiler.Registry.LookupByTypeName("");
    Assert.AreEqual(typeof(object), anonymous.ParameterType);
    Assert.IsFalse(anonymous.UseForSnippets);
}
```

In `ArgumentExtractorTests.cs`, add to `QuotedFixtureSteps`:

```csharp
[Given("the quoted-fixture anything is {}")] public void Anything(object value) { }
```

Add:

```csharp
[Test]
public void Extract_AnonymousParameter_PassesTheRawTextUnconverted()
{
    Assert.AreEqual("42", ExtractViaRegistry("the quoted-fixture anything is 42")[0]);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "CompileStep_AnonymousParameter_MatchesAnyText|Registry_AnonymousParameterType_IsObjectTypedAndNotUsedForSnippets|Extract_AnonymousParameter_PassesTheRawTextUnconverted|Register_ABuiltInName_Throws"`
Expected: FAIL (`{}` currently throws `UndefinedParameterTypeException`; `LookupByTypeName("")` returns `null`; registering `""` currently succeeds instead of throwing).

- [ ] **Step 3: Register the anonymous type in `StepPatternCompiler.cs`**

Add to `BuiltInParameterTypeRegistry._parameterTypes`'s initializer list:
```csharp
new BuiltInParameterType("", new[] { ParameterTypeConstants.AnonymousParameterRegex }, typeof(object), useForSnippets: false),
```
and to `_builtInNames`:
```csharp
"",
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `StepPatternCompilerTests`/`ArgumentExtractorTests` fixtures with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "feat: add the {} anonymous Cucumber Expression parameter type"
```

---

### Task 5: `{long}`, `{double}`, `{byte}` built-in parameter types

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs` (`BuiltInParameterTypeRegistry`'s `_parameterTypes`/`_builtInNames` only)
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs` (`QuotedFixtureSteps` fixture)

**Interfaces:**
- Consumes: `CucumberExpressions.ParameterTypeConstants.IntParameterRegexps`/`FloatParameterRegexpsEn` (already imported, used by the existing `{int}`/`{float}` entries).
- Produces: `StepPatternCompiler.Registry.LookupByTypeName("long"|"double"|"byte")`, each `UseForSnippets: false`.

- [ ] **Step 1: Write the failing tests**

In `StepPatternCompilerTests.cs`, extend `Register_ABuiltInName_Throws`'s cases with:

```csharp
[TestCase("long")]
[TestCase("double")]
[TestCase("byte")]
```

Add:

```csharp
[TestCase("long", typeof(long))]
[TestCase("double", typeof(double))]
[TestCase("byte", typeof(byte))]
public void Registry_NewNumericBuiltIns_HaveTheExpectedParameterTypeAndAreNotUsedForSnippets(string name, Type expected)
{
    var type = StepPatternCompiler.Registry.LookupByTypeName(name);
    Assert.AreEqual(expected, type.ParameterType);
    Assert.IsFalse(type.UseForSnippets);
}
```

In `ArgumentExtractorTests.cs`, add to `QuotedFixtureSteps`:

```csharp
[Given("the quoted-fixture duration is {long}")] public void Duration(long duration) { }
[Given("the quoted-fixture precision is {double}")] public void Precision(double precision) { }
[Given("the quoted-fixture size is {byte}")] public void Size(byte size) { }
```

Add:

```csharp
[Test]
public void Extract_LongParameter_IsConverted()
{
    Assert.AreEqual(9000000000L, ExtractViaRegistry("the quoted-fixture duration is 9000000000")[0]);
}

[Test]
public void Extract_DoubleParameter_IsConverted()
{
    Assert.AreEqual(3.5d, ExtractViaRegistry("the quoted-fixture precision is 3.5")[0]);
}

[Test]
public void Extract_ByteParameter_IsConverted()
{
    Assert.AreEqual((byte)200, ExtractViaRegistry("the quoted-fixture size is 200")[0]);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Registry_NewNumericBuiltIns_HaveTheExpectedParameterTypeAndAreNotUsedForSnippets|Extract_LongParameter_IsConverted|Extract_DoubleParameter_IsConverted|Extract_ByteParameter_IsConverted|Register_ABuiltInName_Throws"`
Expected: FAIL (`{long}`/`{double}`/`{byte}` are undefined parameter types today; `LookupByTypeName` returns `null`; registering those names currently succeeds instead of throwing).

- [ ] **Step 3: Register the three numeric types in `StepPatternCompiler.cs`**

Add to `BuiltInParameterTypeRegistry._parameterTypes`'s initializer list:
```csharp
new BuiltInParameterType("long", ParameterTypeConstants.IntParameterRegexps, typeof(long), useForSnippets: false),
new BuiltInParameterType("double", ParameterTypeConstants.FloatParameterRegexpsEn, typeof(double), useForSnippets: false),
new BuiltInParameterType("byte", ParameterTypeConstants.IntParameterRegexps, typeof(byte), useForSnippets: false),
```
and to `_builtInNames`: `"long"`, `"double"`, `"byte"`.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `StepPatternCompilerTests`/`ArgumentExtractorTests` fixtures with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "feat: add {long}, {double}, and {byte} built-in Cucumber Expression parameter types"
```

---

### Task 6: Automatic data-table binding to a typed trailing step parameter

**Files:**
- Modify: `Editor/Discovery/ArgumentExtractor.cs` (`Extract`'s trailing-parameter block, plus new private helpers)
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs`

**Interfaces:**
- Consumes: `DataTableConverter.ToList<T>(PickleDataTable)`, `DataTableConverter.ToObject<T>(PickleDataTable)` (ADR 0018, existing public extension methods).
- Produces: no new public surface - `ArgumentExtractor.Extract` now also binds a trailing `List<T>` or plain-class parameter.

- [ ] **Step 1: Write the failing tests**

Add to `FakeSteps` - each takes one ordinary captured parameter plus the new auto-bindable trailing one, the same two-parameter shape `GivenTable`/`GivenDocString` already use for their own trailing `PickleDataTable`/`string`:

```csharp
public void GivenCrateList(string source, List<CrateLine> items) { }
public void GivenArenaConfig(string name, ArenaConfig config) { }
public void GivenNoCtorList(string source, List<NoParameterlessCtor> items) { }
```

Add namespace-level fixtures (new, unique names):

```csharp
class CrateLine
{
    public string Name { get; set; }
    public int Qty { get; set; }
}

class ArenaConfig
{
    public int Rounds { get; set; }
}

class NoParameterlessCtor
{
    public NoParameterlessCtor(int seed) { }
}
```

```csharp
[Test]
public void Extract_AListTrailingParameter_AutoBindsTheStepTableViaToList()
{
    var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenCrateList));
    var table = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null));
    Assert.AreEqual("goods", args[0]);
    var items = (List<CrateLine>)args[1];
    Assert.AreEqual(1, items.Count);
    Assert.AreEqual("sword", items[0].Name);
}

[Test]
public void Extract_AClassTrailingParameter_AutoBindsTheStepTableViaToObject()
{
    var binding = MakeBinding(@"an arena named (.*)", nameof(FakeSteps.GivenArenaConfig));
    var table = new PickleDataTable(new[] { new[] { "rounds", "3" } });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "an arena named Colosseum", table, null));
    Assert.AreEqual("Colosseum", args[0]);
    Assert.AreEqual(3, ((ArenaConfig)args[1]).Rounds);
}

[Test]
public void Extract_AValueTypeTrailingParameter_WithATablePresent_StillThrowsTheCaptureCountMismatch()
{
    // Regression guard: a bare value-type "trailing parameter" must never be treated as auto-bindable,
    // even with a table present. Zero captures + one int parameter is exactly the shape that reaches
    // the new IsAutoBindableTableType check (parameters.Length == captures.Count + 1); int isn't IsClass,
    // so it must fall through to today's existing capture-count mismatch, table or not.
    var binding = MakeBinding(@"^open the vault$", nameof(FakeSteps.GivenGold));
    var table = new PickleDataTable(new[] { new[] { "x" } });
    Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "open the vault", table, null)));
}

[Test]
public void Extract_AListTrailingParameter_WhoseElementHasNoParameterlessConstructor_ThrowsNamingTheElementType()
{
    var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenNoCtorList));
    var table = new PickleDataTable(new[] { new[] { "seed" }, new[] { "1" } });
    var ex = Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null)));
    StringAssert.Contains(nameof(NoParameterlessCtor), ex.Message);
}

[Test]
public void Extract_AutoBoundTable_APickleDataTableConversionException_SurfacesUnwrapped()
{
    var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenCrateList));
    // header/data row cell-count mismatch -> DataTableConverter.ToList throws PickleDataTableConversionException
    var table = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword" } });
    Assert.Throws<PickleDataTableConversionException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null)));
}
```

Add `using System.Collections.Generic;` to the test file if not already present.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Extract_AListTrailingParameter_AutoBindsTheStepTableViaToList|Extract_AClassTrailingParameter_AutoBindsTheStepTableViaToObject|Extract_AValueTypeTrailingParameter_WithATablePresent_StillThrowsTheCaptureCountMismatch|Extract_AListTrailingParameter_WhoseElementHasNoParameterlessConstructor_ThrowsNamingTheElementType|Extract_AutoBoundTable_APickleDataTableConversionException_SurfacesUnwrapped"`
Expected: FAIL (the first two currently throw the capture-count mismatch since `List<CrateLine>`/`ArenaConfig` aren't `PickleDataTable`/`string`; the regression test already passes today but must keep passing; the last two don't yet have a binding path to exercise).

- [ ] **Step 3: Implement the third trailing-parameter branch in `Editor/Discovery/ArgumentExtractor.cs`**

Add `using System.Reflection;` and `using System.Runtime.ExceptionServices;` (if not already present - `System.Reflection` likely already is, via `MethodInfo`/`ParameterInfo` usage).

In `Extract`, after the existing `else if (last == typeof(string)) { ... }` branch, add:

```csharp
else if (step.Table != null && IsAutoBindableTableType(last, out var listElementType))
{
    hasTrailing = true;
    trailing = BindTable(binding, step, last, listElementType, step.Table);
}
```

Add the two new private static helpers:

```csharp
private static bool IsAutoBindableTableType(Type t, out Type listElementType)
{
    listElementType = null;
    if (t == typeof(PickleDataTable) || t == typeof(string) || t == typeof(object))
        return false;
    if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
    {
        listElementType = t.GetGenericArguments()[0];
        return true;
    }
    return t.IsClass && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null;
}

private static object BindTable(StepBinding binding, PickleStep step, Type targetType, Type listElementType, PickleDataTable table)
{
    var isList = listElementType != null;
    var genericDefinition = typeof(DataTableConverter).GetMethod(
        isList ? nameof(DataTableConverter.ToList) : nameof(DataTableConverter.ToObject));

    MethodInfo method;
    try
    {
        method = genericDefinition.MakeGenericMethod(isList ? listElementType : targetType);
    }
    catch (ArgumentException)
    {
        var badType = isList ? listElementType : targetType;
        throw Mismatch(binding, step,
            $"the method expects a data table bound to {targetType.Name}, but {badType.Name} has no public parameterless constructor");
    }

    try
    {
        return method.Invoke(null, new object[] { table });
    }
    catch (TargetInvocationException e) when (e.InnerException != null)
    {
        ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        throw; // unreachable
    }
}
```

Add `using System.Collections.Generic;` for `List<>` if not already present.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `ArgumentExtractorTests` fixture with no filter (confirms the existing `PickleDataTable`/`string`/mismatch tests are untouched).
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ArgumentExtractor.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "feat: ArgumentExtractor auto-binds a typed List<T> or class trailing parameter from the step's data table"
```

---

### Task 7: `DataTableAssert` - diff and assertion helpers

**Files:**
- Modify: `Editor/Discovery/DataTableConverter.cs` (`Normalize`/`PropertiesByNormalizedName<T>`: `private` -> `internal` only)
- Create: `Editor/Discovery/DataTableAssert.cs`
- Test: `Tests/Editor/Discovery/DataTableAssertTests.cs`

**Interfaces:**
- Consumes: `DataTableConverter.Normalize(string)`, `DataTableConverter.PropertiesByNormalizedName<T>()` (widened visibility, this task).
- Produces:
  - `public class PickleDataTableAssertionException : Exception`.
  - `public static class DataTableAssert` with `public static void AssertEquals(this PickleDataTable expected, PickleDataTable actual)` and `public static void AssertEquals<T>(this PickleDataTable expected, IEnumerable<T> actual) where T : new()`.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class StockRow
    {
        public string Name { get; set; }
        public int Qty { get; set; }
    }

    public class DataTableAssertTests
    {
        [Test]
        public void AssertEquals_IdenticalTables_DoesNotThrow()
        {
            var table = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            Assert.DoesNotThrow(() => table.AssertEquals(new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } })));
        }

        [Test]
        public void AssertEquals_AChangedCell_ThrowsWithAMinusActualPlusExpectedPair()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "2" } });
            var actual = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("- | sword | 1 |", ex.Message);
            StringAssert.Contains("+ | sword | 2 |", ex.Message);
        }

        [Test]
        public void AssertEquals_AMissingRowInActual_ThrowsWithAPlusPrefixedRow()
        {
            var expected = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" }, new[] { "potion" } });
            var actual = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" } });
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("+ | potion |", ex.Message);
        }

        [Test]
        public void AssertEquals_AnExtraRowInActual_ThrowsWithAMinusPrefixedRow()
        {
            var expected = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" } });
            var actual = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" }, new[] { "potion" } });
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("- | potion |", ex.Message);
        }

        [Test]
        public void AssertEqualsGeneric_ActualSequenceMatchingTheExpectedTable_DoesNotThrow()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            var actual = new List<StockRow> { new StockRow { Name = "sword", Qty = 1 } };
            Assert.DoesNotThrow(() => expected.AssertEquals(actual));
        }

        [Test]
        public void AssertEqualsGeneric_ActualSequenceWithADifferentValue_ThrowsWithDiff()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "2" } });
            var actual = new List<StockRow> { new StockRow { Name = "sword", Qty = 1 } };
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("- | sword | 1 |", ex.Message);
            StringAssert.Contains("+ | sword | 2 |", ex.Message);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "DataTableAssertTests"`
Expected: FAIL to compile (`DataTableAssert`/`PickleDataTableAssertionException` don't exist yet).

- [ ] **Step 3: Widen visibility in `DataTableConverter.cs`**

Change `private static string Normalize(string text)` to `internal static string Normalize(string text)`, and `private static Dictionary<string, PropertyInfo> PropertiesByNormalizedName<T>()` to `internal static Dictionary<string, PropertyInfo> PropertiesByNormalizedName<T>()`. No other change to this file.

- [ ] **Step 4: Implement `Editor/Discovery/DataTableAssert.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HamerSoft.Pickle.Editor.Parsing;

namespace HamerSoft.Pickle.Editor.Discovery
{
    public class PickleDataTableAssertionException : Exception
    {
        public PickleDataTableAssertionException(string message) : base(message) { }
    }

    public static class DataTableAssert
    {
        public static void AssertEquals(this PickleDataTable expected, PickleDataTable actual)
        {
            if (RowsEqual(expected.Rows, actual.Rows))
                return;

            throw new PickleDataTableAssertionException("Tables were not identical:\n" + FormatDiff(expected.Rows, actual.Rows));
        }

        public static void AssertEquals<T>(this PickleDataTable expected, IEnumerable<T> actual) where T : new()
        {
            var headers = expected.Rows.Count > 0 ? expected.Rows[0] : Array.Empty<string>();
            var properties = DataTableConverter.PropertiesByNormalizedName<T>();
            var rows = new List<IReadOnlyList<string>> { headers };
            foreach (var item in actual)
            {
                var row = new string[headers.Count];
                for (var col = 0; col < headers.Count; col++)
                {
                    row[col] = properties.TryGetValue(DataTableConverter.Normalize(headers[col]), out var property)
                        ? Convert.ToString(property.GetValue(item), CultureInfo.InvariantCulture) ?? ""
                        : "";
                }
                rows.Add(row);
            }
            expected.AssertEquals(new PickleDataTable(rows));
        }

        private static bool RowsEqual(IReadOnlyList<IReadOnlyList<string>> a, IReadOnlyList<IReadOnlyList<string>> b)
        {
            // true iff a.Count == b.Count and a[i].SequenceEqual(b[i]) for every i.
        }

        private static string FormatDiff(IReadOnlyList<IReadOnlyList<string>> expected, IReadOnlyList<IReadOnlyList<string>> actual)
        {
            // No column padding - each cell prints exactly as stored, joined by " | ", so a diff line's
            // text is a direct, exact function of its row's cells (what the tests assert against).
            // For i in [0, min(expected.Count, actual.Count)): if expected[i] equals actual[i], one line
            // via FormatRow("  ", expected[i]); else two lines, FormatRow("- ", actual[i]) followed by
            // FormatRow("+ ", expected[i]). Then any remaining expected[i] (i >= the common count) each
            // get one "+ " line; any remaining actual[i] each get one "- " line. Join every line with "\n".
        }

        private static string FormatRow(string marker, IReadOnlyList<string> row) =>
            marker + "| " + string.Join(" | ", row) + " |";
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `DataTableConverterTests`/`DataTableConverterBuiltInConversionTests`/`DataTableConverterCustomConverterTests` fixtures with no filter (confirms the visibility widening in Step 3 didn't change behavior).
Expected: PASS on all.

- [ ] **Step 6: Commit**

```bash
git add Editor/Discovery/DataTableConverter.cs Editor/Discovery/DataTableAssert.cs Tests/Editor/Discovery/DataTableAssertTests.cs
git commit -m "feat: add DataTableAssert.AssertEquals for a Cucumber-style table diff"
```

---

### Task 8: Backlog card for Unity-specific Cucumber Expression parameter types

**Files:**
- Create (via `dnj`, then hand-edit the generated file): a new card under `Pickle/boards/backlog/todo/`

No tests - this is board housekeeping captured from the reporter's own aside during this plan's design conversation (see spec's Non-goals), not implementation.

- [ ] **Step 1: Create the card**

```bash
dnj new card "Add Unity-specific Cucumber Expression parameter types" -b backlog -p low
```

- [ ] **Step 2: Edit the generated card's body**

Fill in a `## Behaviour` section explaining: `{int}`/`{float}`/`{word}`/`{string}`/`{long}`/`{double}`/`{byte}`/`{}` (this plan) cover primitives, but a Unity project's step definitions commonly need `Vector2`/`Vector3`/`Color`/`Quaternion` arguments too (e.g. `Given the player moves to {vector3}`), which have no sensible built-in regex/converter pair the way a primitive does - this would need per-type parsing conventions (e.g. `"(1, 2, 3)"` or `"1,2,3"`) decided before implementation, unlike this plan's built-ins which reuse the vendored library's existing regex constants. Add a `## Open Questions` section asking which Unity types are worth it and what literal syntax each should accept in a step. Set `labels:` to include `group-2-parameter-types-and-table-conversion` (same board/label the other four numeric/anonymous-type cards used), and link it `relates-to` `add-more-built-in-cucumber-expression-parameter-types`.

- [ ] **Step 3: Commit**

```bash
git add Pickle/boards/backlog/todo/add-unity-specific-cucumber-expression-parameter-types.md Pickle/boards/backlog/todo/add-unity-specific-cucumber-expression-parameter-types.md.meta
git commit -m "dnj: add a backlog card for Unity-specific Cucumber Expression parameter types"
```

---

### Task 9: ADRs, architecture docs, and closing the five board cards

**Files:**
- Create: `docs/adr/0020-auto-convert-enum-nullable-and-guid-arguments.md`
- Create: `docs/adr/0021-anonymous-and-additional-numeric-parameter-types.md`
- Create: `docs/adr/0022-automatic-data-table-binding.md`
- Create: `docs/adr/0023-data-table-diff-and-assertion-helpers.md`
- Modify: `docs/adr/README.md` (four new index rows)
- Modify: `docs/ARCHITECTURE.md` (Discovery section)
- Modify: the five cards under `Pickle/boards/backlog/todo/` (now implemented) via `dnj move`

No new tests - this records decisions Tasks 1-7 already implemented and verified, and closes the board cards.

- [ ] **Step 1: Write the four ADRs**

Follow the existing four-part format (`docs/adr/0015-custom-parameter-types.md`, `docs/adr/0018-data-table-conversion.md`). Each ADR's **Context** is that card's own "Behaviour" section (quote the gap found against the current code); **Decision** is this plan's Decisions section for that sub-feature (Task 1-3 for 0020; Tasks 4-5 for 0021; Task 6 for 0022; Task 7 for 0023); **Consequences** names what each enables and its known limitation (0020: only the no-custom-converter fallback changed, not a converter-result coercion; 0021: `{double}`/`{float}` share a regex and target type, a known duplication; 0022: `object` and a bare value type are deliberately excluded from auto-binding; 0023: the diff is positional, not LCS-aligned); **References** point to this plan, the spec (`docs/superpowers/specs/2026-11-24-group-2-parameter-types-and-table-conversion-design.md`), and each ADR's own board card(s) (`Pickle/boards/backlog/todo/auto-convert-enums-nullable-types-and-guid-in-step-arguments.md` for 0020, `add-the-anonymous-parameter-type.md` + `add-more-built-in-cucumber-expression-parameter-types.md` for 0021, `bind-data-tables-to-typed-step-parameters-automatically.md` for 0022, `add-data-table-diff-and-assertion-helpers.md` for 0023).

- [ ] **Step 2: Add the four rows to `docs/adr/README.md`'s index table**

```
| [0020](0020-auto-convert-enum-nullable-and-guid-arguments.md) | Auto-convert enum, Nullable<T>, and Guid step/table arguments | Accepted |
| [0021](0021-anonymous-and-additional-numeric-parameter-types.md) | Add the anonymous ({}) and long/double/byte built-in parameter types | Accepted |
| [0022](0022-automatic-data-table-binding.md) | Automatically bind a step's data table to a typed trailing parameter | Accepted |
| [0023](0023-data-table-diff-and-assertion-helpers.md) | Data table diff and assertion helpers | Accepted |
```

- [ ] **Step 3: Update `docs/ARCHITECTURE.md`**

In the Discovery section, after the existing `DataTableConverter` bullet: add one bullet for the enum/`Nullable<T>`/`Guid` fallback (`ValueCoercion`, shared by `ArgumentExtractor` and `DataTableConverter`, see ADR 0020); one for the `{}`/`{long}`/`{double}`/`{byte}` built-ins (see ADR 0021); one for `ArgumentExtractor`'s automatic `List<T>`/class trailing-parameter table binding (see ADR 0022); one for `DataTableAssert` (see ADR 0023).

- [ ] **Step 4: Move the five cards to Done**

```bash
dnj move auto-convert-enums-nullable-types-and-guid-in-step-arguments done
dnj move add-the-anonymous-parameter-type done
dnj move add-more-built-in-cucumber-expression-parameter-types done
dnj move bind-data-tables-to-typed-step-parameters-automatically done
dnj move add-data-table-diff-and-assertion-helpers done
```

- [ ] **Step 5: Commit**

```bash
git add docs/adr/0020-auto-convert-enum-nullable-and-guid-arguments.md docs/adr/0021-anonymous-and-additional-numeric-parameter-types.md docs/adr/0022-automatic-data-table-binding.md docs/adr/0023-data-table-diff-and-assertion-helpers.md docs/adr/README.md docs/ARCHITECTURE.md Pickle/boards/backlog
git commit -m "docs: record ADRs 0020-0023 and move the five group-2 cards to Done"
```
