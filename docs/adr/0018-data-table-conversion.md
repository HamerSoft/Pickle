# 0018. Support converting a step's data table to a typed object or list

**Status:** Partially superseded by [0022](0022-automatic-data-table-binding.md) (the rejection of automatic trailing-parameter binding only; the rest of this decision is unchanged and still Accepted)
**Date:** 2026-11-23

## Context

`PickleDataTable` is a plain `IReadOnlyList<IReadOnlyList<string>>` of rows, header row included.
`ArgumentExtractor.Extract` passes it through to a step method unconverted. Every step wanting
typed table data - a `List<InventoryItem>`, or a single settings object keyed by a two-column
table - hand-rolled its own row-by-row parsing and type coercion, duplicated across the suite.
This was flagged during a Cucumber/Reqnroll gap analysis (2026-11-17) as one of the top crucial
gaps, expected to build on the per-cell converter plumbing `[ParameterType]`/
`ParameterTypes.Register<T>` already introduced (ADR 0015).

That registry did not fully support the expected reuse. `BuiltInParameterTypeRegistry.Register`
stored every custom registration's return type as `typeof(object)` - it tracked `name -> converter`
but never `name -> actual .NET type`, because `ParameterTypes.Register<T>` erases `T` into a
`Func<string, object>` before the registry ever sees it. Reusing a custom converter (e.g.
`{color}`) for a table column typed `Color` needed a lookup keyed by that return type, which the
registry could not answer without a small extension.

## Decision

`DataTableConverter` (`Editor/Discovery`) provides `ToList<T>(this PickleDataTable table)` and
`ToObject<T>(this PickleDataTable table)`, called manually from inside a step method's body - the
method still declares `PickleDataTable` as its trailing parameter, and `ArgumentExtractor` is not
touched. Automatic binding of a typed trailing parameter was considered and rejected: it would
have meant changing `ArgumentExtractor`'s already-tested trailing-parameter logic for a
convenience the manual call achieves just as well.

- `ToList<T>` treats the table's first row as headers and converts every following row to one
  `T`. `ToObject<T>` treats a two-column table as `(key, value)` pairs with no header row, and
  populates one `T` instance.
- A header or key matches a property on `T` by name - case-insensitive, ignoring spaces and
  underscores - or by an explicit `[TableColumn("name")]` override when they don't line up.
  Matching is lenient both directions: an unmatched header/key is ignored, an unmatched property
  is left at its default value.
- Per-cell coercion first asks `StepPatternCompiler.TryGetConverterForType(propertyType,
  typeof(T).Assembly, out converter)` - a new lookup, scoped to the custom parameter types
  registered from `T`'s own assembly - and falls back to `Convert.ChangeType` exactly as
  `ArgumentExtractor.Convert` already does for every built-in and unregistered type. Two custom
  converters registered from the same assembly with the same return type is a loud,
  `PickleParameterTypeConflictException`-wrapping failure, not a silent pick.
- The assembly scoping (rather than a global, process-wide return-type match) was added after
  design review: a global match would mean two unrelated custom types anywhere in the suite that
  happen to share a return type break every table conversion to that type, everywhere - not just
  the two converters that collide. Scoping the lookup to `typeof(T).Assembly` was judged cheap
  here (unlike ADR 0015's rejection of assembly-scoping for the registry itself): `ToList<T>`/
  `ToObject<T>` are ordinary generic methods with `typeof(T)` already in hand at call time, with no
  `StepAttribute.Compiled`-style lazy, assembly-agnostic compile path to disturb.
- `StepPatternCompiler.Register` gained an optional fifth parameter, `Type returnType = null`,
  defaulting to `typeof(object)` - every existing call site keeps compiling and behaving exactly as
  before. Only the `[ParameterType]` attribute path and `ParameterTypes.Register<T>` now pass the
  real return type.

## Consequences

- No change to `ArgumentExtractor`, or to `[ParameterType]`'s or `ParameterTypes.Register<T>`'s
  existing public call shape. The registry extension is additive and internal.
- A custom parameter type's converter (e.g. `{color}`) is now reusable inside a table cell without
  redefining the same conversion logic a second time, as long as the converter and the table's `T`
  are registered from/declared in the same assembly.
- Known limitation: two unrelated custom parameter types registered from the same assembly that
  happen to share a `.NET` return type cannot both be used for table-cell reuse - the ambiguous
  lookup throws rather than silently picking one, and there is no per-property override to name
  which converter to use. Accepted for v1; a future card could add one if this proves a problem in
  practice.
- As a side effect, a custom registration's stored `ParameterType` (read by
  `MissingStepSnippetGenerator` for missing-step suggestions) is now its real return type instead
  of always `typeof(object)`, so a suggested snippet for a step using a custom parameter type now
  names the correct C# type.

## References

- `docs/superpowers/specs/2026-11-23-data-table-conversion-design.md`
- Board card: `Pickle/boards/backlog/in-progress/support-converting-a-data-table-to-a-typed-object-or-list.md`
- `Editor/Discovery/DataTableConverter.cs` (`ToList`, `ToObject`, `TableColumnAttribute`,
  `PickleDataTableConversionException`), `Editor/Parsing/StepPatternCompiler.cs`
  (`Register`, `TryGetConverterForType`).
