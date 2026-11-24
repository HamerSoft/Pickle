---
title: Support converting a step's data table to a typed object or list
date: 2026-11-23
reporter: Ruben Hamers
status: design
---

# Support converting a step's data table to a typed object or list

## Intent and why

From `Pickle/boards/backlog/in-progress/support-converting-a-data-table-to-a-typed-object-or-list.md`:
`PickleDataTable` (`Editor/Parsing/PickleDocumentModel.cs`) is just
`IReadOnlyList<IReadOnlyList<string>>` of rows, header row included. `ArgumentExtractor.Extract`
passes it straight through, unconverted, as the trailing parameter when a step method's last
parameter is typed `PickleDataTable`. Every step wanting typed rows (a `List<InventoryItem>`, or
a single settings object keyed by a two-column table) hand-rolls its own row-by-row parsing and
type coercion, duplicated across the suite. Found during the reporter's Cucumber/Reqnroll gap
analysis (2026-11-17) - flagged as one of the top crucial gaps, with the smallest architecture
impact of the three, expected to build on the per-cell converter plumbing
(`[ParameterType]`/`ParameterTypes.Register<T>`, ADR 0015) rather than needing a new registry
tier.

**Checked directly - one piece of that expectation doesn't hold as-is:** `StepPatternCompiler`'s
custom-type registry (`BuiltInParameterTypeRegistry`, `StepPatternCompiler.cs:152-222`) stores
every custom registration's `.NET` return type as `typeof(object)`
(`StepPatternCompiler.cs:194`) - it only tracks `name -> converter`, never `name -> actual
return type`, because `ParameterTypes.Register<T>` erases `T` into a `Func<string, object>`
before the registry ever sees it. Reusing a custom converter (e.g. `{color}`) for a table column
typed `Color` needs a lookup keyed by that return type, which the registry cannot answer today.
This card's implementation extends the registry to track it (see Decisions) rather than treating
it as pure reuse of unmodified code.

## Goals

- `DataTableConverter.ToList<T>(table)`: a multi-row table (header row + N data rows) becomes a
  `List<T>`, one `T` per data row, columns matched to `T`'s public writable properties.
- `DataTableConverter.ToObject<T>(table)`: a two-column, no-header table (`| key | value |` rows,
  every row a pair) becomes one `T` instance, each row's first column matched to a property, the
  second column its value.
- Column/key text matches a property name by convention - case-insensitive, ignoring spaces and
  underscores (`qty` / `Qty` / `item_name` / `Item Name` all match `Qty` / `ItemName`) - with
  `[TableColumn("name")]` on the property as an explicit override when they don't line up.
- Per-cell conversion reuses a registered custom parameter-type converter when exactly one custom
  type **registered from `T`'s own assembly** has a return type matching the target property type
  (so a `{color}`-style converter registered for `Color` in the same assembly as the table's `T`
  also fires for a `Color`-typed table column), falling back to `System.Convert.ChangeType`
  otherwise - the same fallback `ArgumentExtractor.Convert` already uses for every built-in and
  unregistered type today, unchanged. Two custom types registered from the *same* assembly with
  the same return type is a loud failure (see Decisions), not a silent pick.
- A step method keeps declaring `PickleDataTable` as its trailing parameter and calls
  `table.ToList<T>()` / `table.ToObject<T>()` itself inside the method body - `ArgumentExtractor`
  is not touched.

## Non-goals

- No automatic binding of a typed trailing parameter (`List<InventoryItem> items` directly as the
  step method's last parameter) - the reporter picked the manual-call shape specifically to avoid
  touching `ArgumentExtractor`'s already-tested trailing-parameter logic. A future card can revisit
  this; nothing here forecloses it.
- No nested/complex property types (a `List<T>` or object-typed property on `T` itself) - every
  mapped property is a single scalar value coerced from one cell's string, exactly like a step
  method parameter is today. This isn't separately validated: a header/key that happens to match
  such a property is simply attempted like any other, and fails through the normal conversion-
  failure path (see Decisions) when `Convert.ChangeType` can't make sense of it - the same outcome
  a bad built-in coercion gets in `ArgumentExtractor` today.
- No support for multiple Examples-style Scenario Outline tables feeding this - this operates on
  one step's `PickleDataTable` only.
- No change to `[ParameterType]`'s or `ParameterTypes.Register<T>`'s existing public call shape -
  the registry extension (tracking a custom type's return type) is additive and internal.

## Approaches considered

1. **Convenience methods on `PickleDataTable` itself** (`table.ToList<T>()` as instance methods
   declared on the model class). Rejected - `PickleDocumentModel.cs`'s own doc comment calls
   `PickleFeature`/`PickleStep`/`PickleDataTable` "Pickle's own, minimal document model... a thin
   projection", with zero behavior beyond holding parsed data. Adding conversion logic there mixes
   a parsing-layer model with a discovery-layer concern.
2. **A separate `DataTableConverter` type, as extension methods on `PickleDataTable`** - chosen.
   Lives in `Editor/Discovery`, alongside `ArgumentExtractor` (the sibling "convert a capture
   value for a step method" concern). Declared as `this PickleDataTable table` extension methods
   so call sites read as `table.ToList<T>()` / `table.ToObject<T>()` without needing a static
   class name at the call site, while `PickleDocumentModel.cs` itself gains no new code.
3. **Automatic trailing-parameter binding in `ArgumentExtractor`** (Option 2 from the design
   conversation). Rejected per reporter's explicit choice - touches tested binding logic for a
   convenience the manual call achieves just as well, and the card's own notes call for the
   smallest architecture impact of the three gap-analysis cards.
4. **Reuse registered custom parameter-type converters for cell coercion, keyed by return type**
   - chosen, with a registry extension (see Decisions) - versus **keep table-cell coercion
   independent of the custom registry** (`Convert.ChangeType`-only, no reuse). The reporter chose
   reuse explicitly once the registry gap above was surfaced; the cost is a small, additive change
   to `StepPatternCompiler.Register`'s internal signature, not a new registry tier.
5. **Scoping the return-type match**, once reuse was chosen: match globally across every custom
   registration in the process, or scope it to the table's own `T`. A global match means two
   unrelated custom types anywhere in the suite that happen to share a `.NET` return type (two
   different types both returning `string`, say) break *every* table conversion to that type,
   everywhere, including code with no relation to either converter - caught during the design
   review, not requested by the card. Scoped to `typeof(T).Assembly` - chosen. Unlike ADR 0015's
   rejection of assembly-scoping for the registry itself (which would have meant threading
   assembly context through `StepAttribute.Compiled`'s lazy, assembly-agnostic self-compile),
   `DataTableConverter.ToList<T>`/`ToObject<T>` are ordinary generic methods called at
   scenario-execution time with `typeof(T)` already in hand - no lazy-compile path to disturb, so
   scoping the *lookup* (not the registration) costs nothing architecturally. This shrinks the
   collision window to "two custom types registered from the same assembly as `T` share a return
   type," which is still possible and still a loud failure (see Decisions), not silently resolved.

## Decisions

### Registry extension: track and index custom converters by return type and source assembly

`StepPatternCompiler.Register` (currently `Register(string name, string pattern, Func<string,
object> converter, object source)`) gains a fifth parameter, `Type returnType`:

- `ParameterTypes.Register<T>(name, pattern, converter)` passes `typeof(T)` - it already has `T`
  at the call site.
- The `[ParameterType]` attribute path (`ParameterTypeRegistry.ScanMethod`) passes
  `method.ReturnType` - already available via reflection, no new validation needed since the
  method's shape check already rejects a `void` return.
- `BuiltInParameterTypeRegistry._custom` (`Dictionary<string, (string Pattern, Func<string,
  object> Converter, object Source)>`) gains the return type as a fourth tuple element, plus a
  fifth, `Assembly SourceAssembly`, derived once at registration time from the existing `source`
  value: `source` is always either the attributed `MethodInfo` (attribute path) or the original
  `Func<string, T>` delegate (static-call path, per ADR 0015's dedup rule) - both expose their
  declaring assembly (`MethodInfo.DeclaringType.Assembly`, or `Delegate.Method.DeclaringType.Assembly`
  for the lambda/method the delegate wraps), so no new parameter is needed to capture it. The
  `BuiltInParameterType` instance created for a custom registration (`StepPatternCompiler.cs:194`)
  stores the real return type instead of the current `typeof(object)` placeholder - a latent
  correctness gap in the existing code (that field was already read by
  `MissingStepSnippetGenerator` for snippet suggestions, where `object` was silently producing a
  wrong suggested parameter type for any custom type; this fixes that as a side effect).
- A new internal lookup, `StepPatternCompiler.TryGetConverterForType(Type target, Assembly
  scopeAssembly, out Func<string, object> converter)`: scans `_custom` for entries whose stored
  return type equals `target` **and** whose stored `SourceAssembly` equals `scopeAssembly`.
  - Zero matches: returns `false` (caller falls back to `Convert.ChangeType`, unchanged from
    today).
  - Exactly one match: returns that converter.
  - More than one match (two custom types, both registered from `scopeAssembly`, both returning
    `target`): throws `PickleParameterTypeConflictException` naming every conflicting registered
    name, `target`, and `scopeAssembly` - reusing the existing exception type from ADR 0015 rather
    than adding a new one, consistent with ADR 0012 (one failure surface). Silently picking one
    would risk converting a cell with the wrong converter; a loud, named failure at the point of
    ambiguity is preferred over a guess. Narrowing the scan to `scopeAssembly` first (chosen in
    Approaches, above) means this only fires for a same-assembly collision, not a process-wide one.

This is additive to an `internal` method signature and an `internal` lookup - no public API
changes, no change to `ParameterTypes.Register<T>`'s or `[ParameterType]`'s existing public
shape.

### `DataTableConverter`: extension methods, `Editor/Discovery/DataTableConverter.cs`

```csharp
public static class DataTableConverter
{
    public static List<T> ToList<T>(this PickleDataTable table) where T : new();
    public static T ToObject<T>(this PickleDataTable table) where T : new();
}
```

**`ToList<T>`:** `table.Rows[0]` is the header row; every row after it becomes one `T` via `new
T()` plus property assignment. `T` must have a public parameterless constructor (the `where T :
new()` constraint enforces this at compile time for callers; a non-conforming `T` simply won't
compile, so no runtime check or thrown exception is needed for this case).

**`ToObject<T>`:** no header row - every row in the table is a `(key, value)` pair, so the table
must have exactly 2 columns. A table with any other column count throws
`PickleDataTableConversionException` naming the actual column count.

**Column/key matching, shared by both methods:**
- Normalize both the header/key text and each candidate property name the same way: strip spaces
  and underscores, lowercase (`"Item Name"`, `"item_name"`, `"ItemName"` all normalize to
  `"itemname"`).
- A property decorated `[TableColumn("explicit-name")]` is matched by normalizing
  `"explicit-name"` the same way, instead of the property's own name - for a header/key that
  wouldn't otherwise line up.
- Only public, writable instance properties on `T` are candidates.
- **Lenient on both sides**, matching nothing already in this codebase's table/row handling more
  strictly than `ArgumentExtractor` itself validates captures: a header/key with no matching
  property is ignored (extra descriptive columns are legal); a property with no matching
  header/key is left at its default value (not every property need be present in every table).
  This is a judgment call, not dictated by the card - flagged for review.

**Per-cell conversion**, for a matched `(header/key, property)` pair's raw string value:
1. `StepPatternCompiler.TryGetConverterForType(property.PropertyType, typeof(T).Assembly, out
   converter)` - if found, invoke it; if the result is assignable to the property type, use it
   directly, else attempt `Convert.ChangeType` on the result (mirrors `ArgumentExtractor.Convert`'s
   existing two-step coercion, `ArgumentExtractor.cs:127-155`, byte-for-byte in spirit). A thrown
   `PickleParameterTypeConflictException` (the same-assembly ambiguity case) is caught here and
   re-thrown as `PickleDataTableConversionException` with the row/column/raw-value context added
   and the original message folded in - the same "wrap once, one exception type reaches the
   caller" treatment step 3 already gives every other conversion failure, so a table/object
   conversion only ever surfaces one exception type.
2. Otherwise, `Convert.ChangeType(raw, property.PropertyType, CultureInfo.InvariantCulture)` -
   identical fallback and failure mode to `ArgumentExtractor` today, including its existing
   limitation that an enum property with no registered converter throws (enums have never been
   supported by bare `Convert.ChangeType` in this codebase; this card does not change that).
3. A conversion failure (from either step) throws `PickleDataTableConversionException`, naming
   the row index, column/key, raw value, and target property type - mirroring
   `ArgumentExtractor.Mismatch`'s message shape (`ArgumentExtractor.cs:167-176`).

### New public types

- `[TableColumn(string name)]` (`AttributeUsage(AttributeTargets.Property)`), `Editor/Discovery`,
  alongside `DataTableConverter`.
- `PickleDataTableConversionException`, same shape as `PickleStepArgumentMismatchException` - a
  plain `Exception` subclass with a message, no new fields.

## What's left to the builder

- Exact wording of `PickleDataTableConversionException` messages (follow
  `ArgumentExtractor.Mismatch`'s style).
- Whether the lenient-matching call above (extra headers ignored, missing properties left at
  default) should instead be strict for `ToObject<T>` specifically, since a settings/config object
  built from an unrecognized key is arguably more likely to be a typo worth catching loudly than
  an extra table column is. Decided lenient for both here for consistency and because nothing in
  the card asks for strict validation; revisit if it turns out to matter in practice.
- Whether a dedicated ADR is warranted - past comparable public-API additions (ADR 0014, ADR
  0015, ADR 0016, ADR 0017) suggest yes, given this adds two new public types
  (`DataTableConverter`, `TableColumnAttribute`) plus an internal registry extension.
