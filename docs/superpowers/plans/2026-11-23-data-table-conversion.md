# Data Table Conversion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let a step method convert its own `PickleDataTable` into typed data itself, via two new extension methods - `table.ToList<T>()` for a multi-row table and `table.ToObject<T>()` for a two-column vertical table - matching table columns/keys to `T`'s properties by name (with a `[TableColumn]` override), and reusing a registered custom Cucumber Expression parameter-type converter for a cell when exactly one such converter, registered from `T`'s own assembly, produces the target property's type.

**Architecture:** A new `DataTableConverter` static class (`Editor/Discovery`) provides `ToList<T>`/`ToObject<T>` as extension methods on `PickleDataTable`, called manually from inside a step method's body - `ArgumentExtractor` is untouched. `StepPatternCompiler`'s existing custom-parameter-type registry (ADR 0015) is extended to also track each custom registration's real `.NET` return type and the assembly it was registered from, behind a new `TryGetConverterForType(Type, Assembly, out converter)` lookup that `DataTableConverter` calls per cell, falling back to `Convert.ChangeType` exactly as `ArgumentExtractor` already does for every built-in/unregistered type.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Parsing`/`Editor.Discovery` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-23-data-table-conversion-design.md`

## Global Constraints

- A step method keeps declaring `PickleDataTable` as its trailing parameter; `ArgumentExtractor` is never modified by this plan.
- `DataTableConverter.ToList<T>`/`ToObject<T>` live in `Editor/Discovery/DataTableConverter.cs` as `this PickleDataTable table` extension methods, both constrained `where T : new()`.
- Column/key matching: strip spaces and underscores, lowercase, for both the header/key text and the candidate property name; `[TableColumn("name")]` on a property overrides its own name in that comparison.
- Matching is lenient both directions: a header/key with no matching property is ignored; a property with no matching header/key is left at its default value.
- Per-cell coercion tries a registered custom parameter-type converter first - but only one registered from `typeof(T).Assembly` whose return type equals the property's type - then falls back to `Convert.ChangeType`, identically to `ArgumentExtractor.Convert`'s existing two-step coercion (direct assignability, else `ChangeType` on the converter's result).
- Two or more custom converters registered from the *same* assembly with the *same* return type is a loud failure (`PickleDataTableConversionException`, wrapping `PickleParameterTypeConflictException`) - never a silent pick. A match from a *different* assembly than `T`'s is never considered a match at all (falls through to `Convert.ChangeType` as if unregistered).
- `StepPatternCompiler.Register`'s new 5th parameter (`Type returnType = null`) is optional and defaults internally to `typeof(object)`, so every existing call site (production and test) keeps compiling and behaving exactly as today without being touched.
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.

## Review Focus

- **A data row with a different cell count than the header row (`ToList<T>`)** must throw `PickleDataTableConversionException` naming the row, not let a raw `ArgumentOutOfRangeException`/`IndexOutOfRangeException` escape from indexing a short row. Owned by Task 2.
- **A table with only a header row (`ToList<T>`)** returns an empty list, not an error - easy to get backwards when the loop starts at row 1. Owned by Task 2.
- **An empty table, or one whose rows aren't exactly 2 columns (`ToObject<T>`)** throws `PickleDataTableConversionException` naming the actual column count, not a `NullReferenceException`/`IndexOutOfRangeException` from indexing `Rows[0]` on an empty table. Owned by Task 3.
- **A `[TableColumn]` name with no matching header, and a header with no matching property**, pin the documented lenient behavior (left at default / ignored) with an explicit test each, so it can't quietly become strict later without a test noticing. Owned by Task 2 (headers) and Task 2 (`[TableColumn]` override itself).
- **Two custom converters registered from `T`'s own assembly returning the same property type** must surface as one `PickleDataTableConversionException` from the table-conversion call, not an unwrapped `PickleParameterTypeConflictException` escaping past the method boundary. Owned by Task 4. (A converter registered from a *different* assembly than `T`'s being correctly ignored is already covered by Task 1's own `TryGetConverterForType` tests - not re-tested at the `DataTableConverter` level.)

---

### Task 1: `StepPatternCompiler` tracks each custom converter's return type and source assembly

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs`
- Modify: `Editor/Discovery/ParameterTypeRegistry.cs:137,188`
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces:
  - `internal static void StepPatternCompiler.Register(string name, string pattern, Func<string, object> converter, object source, Type returnType = null)` - the existing 4-parameter behavior is unchanged; omitting `returnType` stores `typeof(object)`, exactly like today.
  - `internal static bool StepPatternCompiler.TryGetConverterForType(Type target, Assembly scopeAssembly, out Func<string, object> converter)` - `false` with no match; the converter when exactly one custom registration both returns `target` and was registered from `scopeAssembly`; throws `PickleParameterTypeConflictException` naming every conflicting registered name, `target`, and `scopeAssembly` when more than one such registration matches.
  - A custom registration's `BuiltInParameterType.ParameterType` (read by `MissingStepSnippetGenerator`) now holds the real return type instead of always `typeof(object)`.

- [ ] **Step 1: Write the failing tests**

Add near the top of `StepPatternCompilerTests.cs` (namespace level, alongside the existing `using`s):
```csharp
class Widget { }
class Gadget { }
```

Extend the fixture's `TearDown` to also clean up the new names this task's tests use:
```csharp
[TearDown]
public void TearDown()
{
    StepPatternCompiler.Unregister("widget");
    StepPatternCompiler.Unregister("widget-two");
}
```

```csharp
[Test]
public void Register_WithAReturnType_StoresItOnTheRegisteredParameterType()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object(), typeof(Widget));
    Assert.AreEqual(typeof(Widget), StepPatternCompiler.Registry.LookupByTypeName("widget").ParameterType);
}

[Test]
public void Register_WithNoReturnType_DefaultsToObject()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
    Assert.AreEqual(typeof(object), StepPatternCompiler.Registry.LookupByTypeName("widget").ParameterType);
}

[Test]
public void TryGetConverterForType_OneMatchInScope_ReturnsItsConverter()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw.ToUpperInvariant(), this, typeof(Widget));
    Assert.IsTrue(StepPatternCompiler.TryGetConverterForType(typeof(Widget), typeof(StepPatternCompilerTests).Assembly, out var converter));
    Assert.AreEqual("RED", converter("red"));
}

[Test]
public void TryGetConverterForType_NoMatch_ReturnsFalse()
{
    Assert.IsFalse(StepPatternCompiler.TryGetConverterForType(typeof(Gadget), typeof(StepPatternCompilerTests).Assembly, out _));
}

[Test]
public void TryGetConverterForType_AMatchFromADifferentAssembly_IsIgnored()
{
    // A source whose declaring type lives in the main Editor assembly, not this test assembly.
    var editorAssemblySource = typeof(StepPatternCompiler).GetMethod(nameof(StepPatternCompiler.Compile));
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, editorAssemblySource, typeof(Widget));

    Assert.IsFalse(StepPatternCompiler.TryGetConverterForType(typeof(Widget), typeof(StepPatternCompilerTests).Assembly, out _),
        "a converter registered from a different assembly must not satisfy a lookup scoped to this one");
}

[Test]
public void TryGetConverterForType_TwoMatchesInTheSameScope_Throws()
{
    StepPatternCompiler.Register("widget", "a", raw => raw, this, typeof(Widget));
    StepPatternCompiler.Register("widget-two", "b", raw => raw, this, typeof(Widget));

    Assert.Throws<PickleParameterTypeConflictException>(() =>
        StepPatternCompiler.TryGetConverterForType(typeof(Widget), typeof(StepPatternCompilerTests).Assembly, out _));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "StepPatternCompilerTests"`
Expected: FAIL to compile (`Register`'s 5-argument overload and `TryGetConverterForType` don't exist yet).

- [ ] **Step 3: Implement in `StepPatternCompiler.cs`**

Add `using System.Reflection;` to the file's existing `using` block (needed for `Assembly`/`MethodInfo` below - not currently imported).

Change `BuiltInParameterTypeRegistry._custom`'s value tuple to add two fields:
```csharp
private readonly Dictionary<string, (string Pattern, Func<string, object> Converter, object Source, Type ReturnType, Assembly SourceAssembly)> _custom = ...
```

Add a private helper that derives the assembly a registration "came from" from its existing `source` value - the attribute path always passes a `MethodInfo`, the static-call path (`ParameterTypes.Register<T>`) always passes the original `Func<string, T>` delegate (per ADR 0015's dedup rule), and any other `source` (e.g. a raw test fixture object) falls back to its own runtime type's assembly:
```csharp
private static Assembly SourceAssemblyOf(object source) => source switch
{
    MethodInfo mi => mi.DeclaringType.Assembly,
    Delegate d => d.Method.DeclaringType.Assembly,
    _ => source.GetType().Assembly,
};
```

Change `Register`'s signature to `public void Register(string name, string pattern, Func<string, object> converter, object source, Type returnType = null)`. Keep every existing built-in-name/conflict/idempotent-repeat check exactly as today; when storing a new entry, store `returnType ?? typeof(object)` as `ReturnType` and `SourceAssemblyOf(source)` as `SourceAssembly`, and pass that same resolved `ReturnType` (instead of the current hardcoded `typeof(object)`) into the `BuiltInParameterType` added to `_parameterTypes`.

Add:
```csharp
public bool TryGetConverterForType(Type target, Assembly scopeAssembly, out Func<string, object> converter)
{
    var matches = _custom.Where(kv => kv.Value.ReturnType == target && kv.Value.SourceAssembly == scopeAssembly).ToList();
    if (matches.Count == 0)
    {
        converter = null;
        return false;
    }
    if (matches.Count == 1)
    {
        converter = matches[0].Value.Converter;
        return true;
    }
    throw new PickleParameterTypeConflictException(
        $"Multiple custom parameter types registered from assembly '{scopeAssembly.GetName().Name}' return '{target.Name}': {string.Join(", ", matches.Select(m => m.Key))}.");
}
```

Expose it on `StepPatternCompiler` itself, delegating to the one shared `_registry` instance, matching `TryGetConverter`'s existing delegation style:
```csharp
internal static bool TryGetConverterForType(Type target, Assembly scopeAssembly, out Func<string, object> converter) =>
    _registry.TryGetConverterForType(target, scopeAssembly, out converter);
```

- [ ] **Step 4: Update the two existing `Register` call sites to pass the real return type**

In `Editor/Discovery/ParameterTypeRegistry.cs`:
- `ScanMethod` (line 137): `StepPatternCompiler.Register(attribute.Name, attribute.Pattern, raw => InvokeConverter(method, raw), method, method.ReturnType);`
- `ParameterTypes.Register<T>` (line 188): `StepPatternCompiler.Register(name, pattern, raw => (object)converter(raw), converter, typeof(T));`

- [ ] **Step 5: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors (Mono, then CoreCLR per Global Constraints), plus the full `ParameterTypeRegistryTests`/`ArgumentExtractorTests` fixtures with no filter, to confirm the `Register` signature change didn't regress any existing call site.
Expected: PASS on all.

- [ ] **Step 6: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Editor/Discovery/ParameterTypeRegistry.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs
git commit -m "feat: StepPatternCompiler tracks each custom converter's return type and source assembly"
```

---

### Task 2: `DataTableConverter.ToList<T>`

**Files:**
- Create: `Editor/Discovery/DataTableConverter.cs`
- Test: `Tests/Editor/Discovery/DataTableConverterTests.cs`

**Interfaces:**
- Consumes: `PickleDataTable.Rows` (existing).
- Produces:
  - `[AttributeUsage(AttributeTargets.Property)] public sealed class TableColumnAttribute : Attribute` with `TableColumnAttribute(string name)`, exposing `Name`.
  - `public class PickleDataTableConversionException : Exception`.
  - `public static class DataTableConverter` with `public static List<T> ToList<T>(this PickleDataTable table) where T : new()`.
  - Private helpers later tasks rely on by name: `private static string Normalize(string text)`, `private static Dictionary<string, PropertyInfo> PropertiesByNormalizedName<T>()`, `private static void AssignCell<T>(T instance, PropertyInfo property, string raw, int rowIndex, string columnLabel)`.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class InventoryItem
    {
        public string Name { get; set; }
        public int Qty { get; set; }
    }

    class ItemWithOverride
    {
        [TableColumn("qty")] public int Amount { get; set; }
    }

    public class DataTableConverterTests
    {
        [Test]
        public void ToList_AMultiRowTable_ReturnsOneTPerDataRow()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword", "1" },
                new[] { "shield", "2" },
            });

            var items = table.ToList<InventoryItem>();

            Assert.AreEqual(2, items.Count);
            Assert.AreEqual("sword", items[0].Name);
            Assert.AreEqual(1, items[0].Qty);
            Assert.AreEqual("shield", items[1].Name);
            Assert.AreEqual(2, items[1].Qty);
        }

        [TestCase("Qty")]
        [TestCase("QTY")]
        [TestCase("q_t_y")]
        [TestCase("q t y")]
        public void ToList_HeaderMatching_IsCaseAndSeparatorInsensitive(string header)
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", header },
                new[] { "sword", "1" },
            });

            Assert.AreEqual(1, table.ToList<InventoryItem>()[0].Qty);
        }

        [Test]
        public void ToList_AnExtraUnmatchedHeader_IsIgnored()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty", "notes" },
                new[] { "sword", "1", "sharp" },
            });

            Assert.AreEqual("sword", table.ToList<InventoryItem>()[0].Name);
        }

        [Test]
        public void ToList_APropertyWithNoMatchingHeader_IsLeftAtItsDefault()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name" },
                new[] { "sword" },
            });

            Assert.AreEqual(0, table.ToList<InventoryItem>()[0].Qty);
        }

        [Test]
        public void ToList_ATableColumnOverride_MatchesAHeaderTheOwnPropertyNameWouldNotMatch()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "qty" },
                new[] { "5" },
            });

            Assert.AreEqual(5, table.ToList<ItemWithOverride>()[0].Amount);
        }

        [Test]
        public void ToList_OnlyAHeaderRow_ReturnsAnEmptyList()
        {
            var table = new PickleDataTable(new[] { new[] { "name", "qty" } });
            Assert.IsEmpty(table.ToList<InventoryItem>());
        }

        [Test]
        public void ToList_ARowWithFewerCellsThanTheHeader_ThrowsNamingTheRow()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword" }, // missing the "qty" cell
            });

            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<InventoryItem>());
            StringAssert.Contains("row 1", ex.Message.ToLowerInvariant());
        }

        [Test]
        public void ToList_ACellThatCannotConvert_ThrowsNamingTheRowColumnAndValue()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword", "not-a-number" },
            });

            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<InventoryItem>());
            StringAssert.Contains("not-a-number", ex.Message);
            StringAssert.Contains("Qty", ex.Message);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "DataTableConverterTests"`
Expected: FAIL to compile (`DataTableConverter`/`TableColumnAttribute`/`PickleDataTableConversionException` don't exist yet).

- [ ] **Step 3: Implement `Editor/Discovery/DataTableConverter.cs`**

```csharp
[AttributeUsage(AttributeTargets.Property)]
public sealed class TableColumnAttribute : Attribute
{
    public string Name { get; }
    public TableColumnAttribute(string name) => Name = name;
}

public class PickleDataTableConversionException : Exception
{
    public PickleDataTableConversionException(string message) : base(message) { }
}

public static class DataTableConverter
{
    public static List<T> ToList<T>(this PickleDataTable table) where T : new()
    {
        var properties = PropertiesByNormalizedName<T>();
        var headers = table.Rows[0];
        var result = new List<T>();
        for (var row = 1; row < table.Rows.Count; row++)
        {
            if (table.Rows[row].Count != headers.Count)
                throw new PickleDataTableConversionException(
                    $"ToList<{typeof(T).Name}>: row {row} has {table.Rows[row].Count} cell(s), expected {headers.Count} to match the header row.");

            var instance = new T();
            for (var col = 0; col < headers.Count; col++)
            {
                if (!properties.TryGetValue(Normalize(headers[col]), out var property))
                    continue;
                AssignCell(instance, property, table.Rows[row][col], row, headers[col]);
            }
            result.Add(instance);
        }
        return result;
    }

    private static string Normalize(string text) => text.Replace(" ", "").Replace("_", "").ToLowerInvariant();

    private static Dictionary<string, PropertyInfo> PropertiesByNormalizedName<T>()
    {
        var map = new Dictionary<string, PropertyInfo>();
        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetSetMethod() == null)
                continue;
            var explicitName = property.GetCustomAttribute<TableColumnAttribute>()?.Name;
            map[Normalize(explicitName ?? property.Name)] = property;
        }
        return map;
    }

    private static void AssignCell<T>(T instance, PropertyInfo property, string raw, int rowIndex, string columnLabel)
    {
        object value;
        try
        {
            value = Convert.ChangeType(raw, property.PropertyType, CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
        {
            throw new PickleDataTableConversionException(
                $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\" could not convert to {property.PropertyType.Name} for property {typeof(T).Name}.{property.Name}: {e.Message}");
        }
        property.SetValue(instance, value);
    }
}
```

Needed `using`s: `System`, `System.Collections.Generic`, `System.Globalization`, `System.Reflection`, `HamerSoft.Pickle.Editor.Parsing` (for `PickleDataTable`).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors.
Expected: PASS on both.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/DataTableConverter.cs Tests/Editor/Discovery/DataTableConverterTests.cs
git commit -m "feat: DataTableConverter.ToList<T> converts a multi-row data table to a typed list"
```

---

### Task 3: `DataTableConverter.ToObject<T>`

**Files:**
- Modify: `Editor/Discovery/DataTableConverter.cs`
- Test: `Tests/Editor/Discovery/DataTableConverterTests.cs`

**Interfaces:**
- Consumes: `PropertiesByNormalizedName<T>`, `AssignCell<T>`, `Normalize` (Task 2).
- Produces: `public static T ToObject<T>(this PickleDataTable table) where T : new()`.

- [ ] **Step 1: Write the failing tests**

```csharp
class Settings
{
    public int Volume { get; set; }
    public string Difficulty { get; set; }
}

[Test]
public void ToObject_ATwoColumnTable_PopulatesOneInstance()
{
    var table = new PickleDataTable(new[]
    {
        new[] { "volume", "80" },
        new[] { "difficulty", "hard" },
    });

    var settings = table.ToObject<Settings>();

    Assert.AreEqual(80, settings.Volume);
    Assert.AreEqual("hard", settings.Difficulty);
}

[Test]
public void ToObject_AnUnrecognizedKey_IsIgnored()
{
    var table = new PickleDataTable(new[]
    {
        new[] { "volume", "80" },
        new[] { "unknown-key", "x" },
    });

    Assert.AreEqual(80, table.ToObject<Settings>().Volume);
}

[TestCase(1)]
[TestCase(3)]
public void ToObject_ATableWithoutExactlyTwoColumns_Throws(int columnCount)
{
    var row = new string[columnCount];
    for (var i = 0; i < columnCount; i++) row[i] = $"c{i}";
    var table = new PickleDataTable(new[] { row });

    Assert.Throws<PickleDataTableConversionException>(() => table.ToObject<Settings>());
}

[Test]
public void ToObject_AnEmptyTable_Throws()
{
    var table = new PickleDataTable(new string[0][]);
    Assert.Throws<PickleDataTableConversionException>(() => table.ToObject<Settings>());
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "DataTableConverterTests"`
Expected: FAIL to compile (`ToObject<T>` doesn't exist yet).

- [ ] **Step 3: Implement `ToObject<T>` in `DataTableConverter.cs`**

```csharp
public static T ToObject<T>(this PickleDataTable table) where T : new()
{
    if (table.Rows.Count == 0 || table.Rows[0].Count != 2)
        throw new PickleDataTableConversionException(
            $"ToObject<{typeof(T).Name}> requires a two-column table; got {(table.Rows.Count == 0 ? 0 : table.Rows[0].Count)} column(s).");

    var properties = PropertiesByNormalizedName<T>();
    var instance = new T();
    for (var row = 0; row < table.Rows.Count; row++)
    {
        if (table.Rows[row].Count != 2)
            throw new PickleDataTableConversionException(
                $"ToObject<{typeof(T).Name}>: row {row} has {table.Rows[row].Count} cell(s), expected 2.");

        var key = table.Rows[row][0];
        if (!properties.TryGetValue(Normalize(key), out var property))
            continue;
        AssignCell(instance, property, table.Rows[row][1], row, key);
    }
    return instance;
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors.
Expected: PASS on both.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/DataTableConverter.cs Tests/Editor/Discovery/DataTableConverterTests.cs
git commit -m "feat: DataTableConverter.ToObject<T> converts a two-column data table to a typed instance"
```

---

### Task 4: Per-cell coercion reuses a registered custom converter, scoped to `T`'s assembly

**Files:**
- Modify: `Editor/Discovery/DataTableConverter.cs` (`AssignCell<T>` only)
- Test: `Tests/Editor/Discovery/DataTableConverterTests.cs`

**Interfaces:**
- Consumes: `StepPatternCompiler.TryGetConverterForType(Type, Assembly, out Func<string, object>)` (Task 1).
- Produces: no new public surface - `AssignCell<T>`'s behavior changes per Global Constraints.

- [ ] **Step 1: Write the failing tests**

```csharp
enum Shade { Crimson, Jade }

class ShadedItem
{
    public Shade Color { get; set; }
}

public class DataTableConverterCustomConverterTests
{
    [TearDown]
    public void TearDown()
    {
        StepPatternCompiler.Unregister("shade");
        StepPatternCompiler.Unregister("shade-two");
    }

    [Test]
    public void ToList_APropertyType_UsesARegisteredCustomConverterFromTsOwnAssembly()
    {
        StepPatternCompiler.Register("shade", "crimson|jade", raw => Enum.Parse(typeof(Shade), raw, ignoreCase: true), this, typeof(Shade));

        var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });

        Assert.AreEqual(Shade.Crimson, table.ToList<ShadedItem>()[0].Color);
    }

    [Test]
    public void ToList_NoRegisteredConverterForThePropertyType_FallsBackToChangeTypeAndFailsLikeAnyUnregisteredEnum()
    {
        // Convert.ChangeType has no enum support - without a registered converter this must fail exactly
        // as ArgumentExtractor already does for an unregistered enum parameter.
        var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });
        Assert.Throws<PickleDataTableConversionException>(() => table.ToList<ShadedItem>());
    }

    [Test]
    public void ToList_TwoCustomConvertersInTsOwnAssemblyReturningTheSameType_ThrowsNamingTheConflict()
    {
        StepPatternCompiler.Register("shade", "crimson|jade", raw => Enum.Parse(typeof(Shade), raw, ignoreCase: true), this, typeof(Shade));
        StepPatternCompiler.Register("shade-two", "crimson|jade", raw => Enum.Parse(typeof(Shade), raw, ignoreCase: true), this, typeof(Shade));

        var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });

        var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<ShadedItem>());
        StringAssert.Contains("shade", ex.Message);
    }
}
```

`ShadedItem`/`Shade` live in this test file, so `typeof(ShadedItem).Assembly` is `Tests.Editor` - the same assembly `this` (the test fixture instance) belongs to, which is what makes the first and third tests exercise the "same assembly" reuse/conflict paths for real, not just by coincidence.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "DataTableConverterCustomConverterTests"`
Expected: FAIL (`AssignCell` doesn't consult the registry yet, so the first test gets a `PickleDataTableConversionException` instead of `Shade.Crimson`, and the third test never reaches an ambiguity at all).

- [ ] **Step 3: Replace `AssignCell<T>`'s body in `DataTableConverter.cs`**

```csharp
private static void AssignCell<T>(T instance, PropertyInfo property, string raw, int rowIndex, string columnLabel)
{
    object value;
    try
    {
        if (StepPatternCompiler.TryGetConverterForType(property.PropertyType, typeof(T).Assembly, out var converter))
        {
            var converted = converter(raw);
            value = property.PropertyType.IsInstanceOfType(converted)
                ? converted
                : Convert.ChangeType(converted, property.PropertyType, CultureInfo.InvariantCulture);
        }
        else
        {
            value = Convert.ChangeType(raw, property.PropertyType, CultureInfo.InvariantCulture);
        }
    }
    catch (PickleParameterTypeConflictException e)
    {
        throw new PickleDataTableConversionException($"row {rowIndex}, column \"{columnLabel}\": {e.Message}");
    }
    catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException)
    {
        throw new PickleDataTableConversionException(
            $"row {rowIndex}, column \"{columnLabel}\" value \"{raw}\" could not convert to {property.PropertyType.Name} for property {typeof(T).Name}.{property.Name}: {e.Message}");
    }
    property.SetValue(instance, value);
}
```

This is the only change in the file - `ToList`/`ToObject` call `AssignCell` exactly as before. Add `using HamerSoft.Pickle.Editor.Parsing;` if not already present (for `PickleParameterTypeConflictException`).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `DataTableConverterTests` fixture (Tasks 2-3's tests) with no filter, to confirm the `AssignCell` rewrite didn't change their (unregistered-type) behavior.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/DataTableConverter.cs Tests/Editor/Discovery/DataTableConverterTests.cs
git commit -m "feat: table cell conversion reuses a registered custom parameter type scoped to T's assembly"
```

---

### Task 5: ADR and architecture docs

**Files:**
- Create: `docs/adr/0018-data-table-conversion.md`
- Modify: `docs/adr/README.md` (index row)
- Modify: `docs/ARCHITECTURE.md` (Discovery section, after the `ArgumentExtractor` bullet)

No new tests - this task records the decision Tasks 1-4 already implemented and verified.

- [ ] **Step 1: Write `docs/adr/0018-data-table-conversion.md`**

Follow the existing four-part format (see `docs/adr/0015-custom-parameter-types.md`): **Context** (every step wanting typed table data hand-rolled its own parsing; found during the gap analysis), **Decision** (manual `table.ToList<T>()`/`table.ToObject<T>()` extension methods, not automatic trailing-parameter binding; convention + `[TableColumn]` column matching, lenient both directions; per-cell custom-converter reuse scoped to `typeof(T).Assembly`, loud on a same-assembly conflict), **Consequences** (no `ArgumentExtractor` changes; a custom parameter type's converter is now reusable in a table cell without redefining it; the known limitation that two unrelated custom types sharing a return type in the same assembly must use distinct names/avoid the collision, since there's no per-property override to disambiguate), **References** (the spec at `docs/superpowers/specs/2026-11-23-data-table-conversion-design.md` and the board card at `Pickle/boards/backlog/in-progress/support-converting-a-data-table-to-a-typed-object-or-list.md`).

- [ ] **Step 2: Add the row to `docs/adr/README.md`'s index table**

`| [0018](0018-data-table-conversion.md) | Support converting a step's data table to a typed object or list | Accepted |`

- [ ] **Step 3: Update `docs/ARCHITECTURE.md`**

After the `**`ArgumentExtractor`**` bullet in the Discovery section (around line 89), add a new bullet: `DataTableConverter` provides `ToList<T>`/`ToObject<T>` extension methods on `PickleDataTable`, called manually from a step method's body; column/key text matches a property by name (case/underscore/space-insensitive, or `[TableColumn]` override), and a cell reuses a registered custom parameter-type converter when exactly one such converter, registered from `T`'s own assembly, returns the property's type - otherwise `Convert.ChangeType`, identically to `ArgumentExtractor`. See ADR 0018.

- [ ] **Step 4: Commit**

```bash
git add docs/adr/0018-data-table-conversion.md docs/adr/README.md docs/ARCHITECTURE.md
git commit -m "docs: record the data-table-conversion ADR and update the architecture note"
```
