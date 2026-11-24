# 0023. Data table diff and assertion helpers

**Status:** Accepted
**Date:** 2026-11-24

## Context

Data table conversion (ADR 0018) covers turning a table into typed objects (`ToList<T>`,
`ToObject<T>`), but had no equivalent of Cucumber's `DataTable.diff()` or Reqnroll's
`CompareToSet`/`CompareToInstance` for the other common use of a data table: asserting that an
*actual* result matches an *expected* table written in the feature file. A step wanting that
behaviour had to convert the table to a list and hand-write the comparison/diff logic itself every
time - half of what data tables are normally used for in Cucumber-family tools, with the other
half (building typed input) already covered by `ToList<T>`/`ToObject<T>`. The reporter's explicit
choice, settled before implementation, was a full Cucumber-style diff (missing/extra/changed
rows) rather than a bare equality assertion.

## Decision

A new sibling type, `DataTableAssert` (`Editor/Discovery/DataTableAssert.cs`), adds two extension
methods on `PickleDataTable`:

```csharp
public class PickleDataTableAssertionException : Exception { ... }

public static class DataTableAssert
{
    public static void AssertEquals(this PickleDataTable expected, PickleDataTable actual);
    public static void AssertEquals<T>(this PickleDataTable expected, IEnumerable<T> actual) where T : new();
}
```

- `AssertEquals(expected, actual)`: a cheap row-by-row, cell-by-cell `SequenceEqual` (`RowsEqual`)
  short-circuits to success with no allocation when the tables already match. On a mismatch, it
  builds a column-aligned diff (`FormatDiff`): for each index common to both tables, a row with
  identical cells prints once with a two-space marker (`"  | ... |"`); a row at the same index with
  different cells prints twice - once prefixed `"- "` (the actual row) and once `"+ "` (the
  expected row), Cucumber-Ruby's own two-line convention for a changed row. Any remaining row
  index beyond the shorter table's length prints once: `"+ "` for a row only `expected` has
  (expected table is longer), `"- "` for a row only `actual` has. There is no column padding -
  each cell prints exactly as stored (`FormatRow`: `marker + "| " + string.Join(" | ", row) + " |"`).
  A mismatch throws `PickleDataTableAssertionException` with the message
  `"Tables were not identical:\n" + <diff>`.
- `AssertEquals<T>(expected, actual)`: builds a same-shaped `PickleDataTable` from `actual` by
  reusing `expected`'s own header row (row 0) and `DataTableConverter`'s existing column-matching
  helpers - `Normalize` and `PropertiesByNormalizedName<T>`, both widened from `private` to
  `internal` in `DataTableConverter` for this reuse, with no behavior change to either. For each
  item in `actual` and each of `expected`'s headers, the matched property's value is stringified
  (`Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""`); a header with no matching
  property on `T` renders as an empty cell, consistent with `DataTableConverter`'s already-lenient
  "unmatched is left/ignored" rule (ADR 0018) rather than treated as an error here. The resulting
  table is handed to the raw `AssertEquals(PickleDataTable, PickleDataTable)` overload above, so
  both entry points share one diff implementation.
- The diff is **positional**, not LCS-aligned: a row that moved to a different index (but is
  otherwise unchanged) is reported as a changed/missing/extra row rather than recognized as the
  same row relocated. This was a deliberate, scoped-down first cut - an LCS-style alignment that
  detects a moved row as unchanged is a nice-to-have UX feature (matching Cucumber-JVM/Ruby's own
  diff more closely), not a correctness requirement for "do these tables match."

## Consequences

- A step can assert an expected feature-file table against either a raw actual
  `PickleDataTable` or a typed `IEnumerable<T>` result, with a readable diff on failure that
  names exactly which rows were unchanged, changed, missing, or extra - without hand-writing
  comparison logic per step, closing the gap against Cucumber's `DataTable.diff()`/Reqnroll's
  `CompareToSet`/`CompareToInstance`.
- `DataTableConverter` stays scoped to "table -> typed data" (ADR 0018) and `DataTableAssert` to
  "is this table equal to this data" - the only change to `DataTableConverter` itself is widening
  `Normalize`/`PropertiesByNormalizedName<T>` from `private` to `internal` so `DataTableAssert`
  can reuse them instead of duplicating column-matching logic a second time.
- Known, accepted limitation: the diff is positional. Two tables that contain the same rows in a
  different order are reported as fully mismatched (every row shown as changed/missing/extra)
  rather than as a reordering. Row-reordering-aware diffing (LCS-style alignment) is deferred;
  nothing about the current `PickleDataTableAssertionException` message format or `AssertEquals`
  signature would need to change to add it later.

## References

- `docs/superpowers/plans/2026-11-24-group-2-parameter-types-and-table-conversion.md`
- `docs/superpowers/specs/2026-11-24-group-2-parameter-types-and-table-conversion-design.md`
- Board card: `Pickle/boards/backlog/done/add-data-table-diff-and-assertion-helpers.md`
- `Editor/Discovery/DataTableAssert.cs` (`AssertEquals`, `RowsEqual`, `FormatDiff`, `FormatRow`),
  `Editor/Discovery/DataTableConverter.cs` (`Normalize`, `PropertiesByNormalizedName<T>`, widened
  to `internal`).
