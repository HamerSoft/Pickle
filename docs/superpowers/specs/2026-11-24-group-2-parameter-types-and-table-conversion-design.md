---
title: Group 2 - parameter types and table conversion (gap analysis)
date: 2026-11-24
reporter: Ruben Hamers
status: design
---

# Group 2 - parameter types and table conversion

## Intent and why

Five `group-2-parameter-types-and-table-conversion` board cards, all found during the
Cucumber/Reqnroll gap analysis (2026-11-17/24), bundled into one plan/PR at the reporter's
request:

- `auto-convert-enums-nullable-types-and-guid-in-step-arguments`
- `bind-data-tables-to-typed-step-parameters-automatically`
- `add-the-anonymous-parameter-type`
- `add-more-built-in-cucumber-expression-parameter-types`
- `add-data-table-diff-and-assertion-helpers`

Each card's own "Open Questions" section left a product decision unresolved. Those were settled
directly with the reporter rather than guessed:

- `{}` resolves to `object` (not `string`).
- Enum conversion is case-insensitive, with a clear error listing valid values on a bad match.
  The "`TypeDescriptor.GetConverter` as one general fallback" option was **not** chosen - explicit
  per-type branches instead (see Decisions).
- The data-table diff/assertion helper produces a full Cucumber-style diff (missing/extra/changed
  rows), not a bare equality assertion.
- The new built-in numeric types are `{long}`, `{double}`, `{byte}` - not `{short}`,
  `{bigdecimal}`, or `{biginteger}`. Unity-specific types (`Vector3`, `Color`, ...) are
  deliberately **out of scope** here - tracked as a new backlog card instead (see Non-goals).

## Goals

- **Enum/`Nullable<T>`/`Guid` conversion.** `ArgumentExtractor.Convert`'s and
  `DataTableConverter.AssignCell`'s shared fallback (raw captured/cell text with no registered
  custom converter, converted via a plain `Convert.ChangeType`) gains enum (case-insensitive,
  clear error naming valid values), `Nullable<T>` (empty text -> `null`, else convert to the
  underlying type), and `Guid` (`Guid.Parse`) support.
- **Anonymous parameter type.** `{}` is a new built-in Cucumber Expression parameter type,
  matching any text (`ParameterTypeConstants.AnonymousParameterRegex`, vendored as `.*`),
  resolving to `object`.
- **More built-in numeric types.** `{long}`, `{double}`, `{byte}` join the existing
  `{int}`/`{float}`/`{word}`/`{string}` built-ins.
- **Automatic data table binding.** A step method's trailing parameter can be a plain class
  (`SettingsBlock settings`) or a closed `List<T>` (`List<InventoryLine> items`) instead of only
  `PickleDataTable`/`string` - `ArgumentExtractor` auto-binds the step's table to it via the
  existing `DataTableConverter.ToObject<T>`/`ToList<T>` (ADR 0018), reflectively, when the
  trailing parameter isn't `PickleDataTable`, `string`, or `object` and is bindable (see
  Decisions). The manual-call shape from ADR 0018 keeps working unchanged - this is additive.
- **Data table diff/assertion helpers.** `expected.AssertEquals(actual)` (two raw
  `PickleDataTable`s) and `expected.AssertEquals<T>(IEnumerable<T> actual)` (an expected table
  against real typed results) throw `PickleDataTableAssertionException` with a readable,
  column-aligned diff (unchanged rows plain, changed rows shown as a `-`/`+` pair, extra/missing
  rows marked `-`/`+`) when they don't match.

## Non-goals

- Unity-specific parameter types (`{vector3}`, `{color}`, ...). Raised by the reporter while
  deciding the numeric-types card; deliberately split into its own new backlog card (created by
  this plan's last task, not implemented here) rather than folded into
  `add-more-built-in-cucumber-expression-parameter-types`, since it's a different kind of type
  (needs a project-supplied conversion, not a built-in) and a different audience judgment call.
- `{short}`, `{bigdecimal}`, `{biginteger}` - explicitly dropped by the reporter.
- Changing `{float}`'s existing (if slightly misleading) mapping to C# `double` - out of scope,
  would be a breaking change to already-shipped behavior. `{double}` is added alongside it with
  the identical regex and the same `double` target type - a known, accepted duplication (see
  Decisions, numeric types).
- `TypeDescriptor.GetConverter` as a general-purpose enum/Guid/Nullable fallback - the reporter
  chose explicit per-type branches instead.
- Coercing a *custom converter's result* (as opposed to the raw captured/cell text) through the
  new enum/Nullable/Guid logic - both call sites' *other* `Convert.ChangeType` call (coercing an
  already-invoked custom converter's return value) is untouched; this only changes the
  no-custom-converter fallback path, matching the card's own description.
- Row-reordering-aware diffing (an LCS-style alignment that detects a moved row as unchanged).
  The diff/assertion helper compares rows positionally - a first cut, flagged as a known
  simplification, not a correctness bug (Cucumber-JVM/Ruby's own diff is a nice-to-have UX
  feature, not a semantic requirement for "do these tables match").

## Approaches considered

1. **Where to put enum/`Nullable<T>`/`Guid` conversion.** A shared helper used by both
   `ArgumentExtractor.Convert` and `DataTableConverter.AssignCell` - chosen, as `ValueCoercion`
   (`Editor/Discovery/ValueCoercion.cs`) - versus duplicating the same branches in both files.
   Shared wins on DRY grounds and because both sites already do textually identical fallback
   coercion today (`Convert.ChangeType(raw, target, CultureInfo.InvariantCulture)`); a new,
   `internal` method swaps in as a one-line change at each call site with no change to either
   site's existing exception handling (see Decisions - both already catch `FormatException`,
   which is what the new code throws for a bad enum/Guid value).
2. **Automatic data-table binding: in `ArgumentExtractor` vs. a new, separate mechanism.**
   ADR 0018 explicitly deferred this ("Option 2... rejected: it would have meant changing
   `ArgumentExtractor`'s already-tested trailing-parameter logic"). Revisited now because this
   card asks for exactly that, and the existing trailing-parameter block is an `if`/`else if`
   chain that a third branch extends without disturbing the first two (`PickleDataTable`,
   `string`) - the "rejected" cost was about scope creep in ADR 0018's PR, not a structural
   problem with the idea. Chosen: a third branch, gated on `step.Table != null` and a
   bindability check (see Decisions) that deliberately excludes every type the two existing
   branches, or a plain capture, already handle - so no existing passing test's behavior changes.
3. **Auto-bind reflectively via `DataTableConverter.ToList<T>`/`ToObject<T>` vs. duplicating
   their conversion logic in `ArgumentExtractor`.** Reflectively invoking the existing generic
   methods (`MakeGenericMethod` + `Invoke`) - chosen. `ArgumentExtractor` already uses reflection
   throughout (`binding.Method.GetParameters()`), and this is the only way to call a generic
   method whose type argument is only known at runtime as a `Type` from
   `ParameterInfo.ParameterType`. A `PickleDataTableConversionException` from the underlying
   call is unwrapped from the `TargetInvocationException` and rethrown as-is (matching
   `ParameterTypeRegistry.InvokeConverter`'s existing unwrap pattern, ADR 0012) rather than
   wrapped a second time in a generic mismatch message - the table-conversion error already names
   the row/column/value, which a second wrapping would only bury.
4. **Data-table diff: full row/cell diff vs. plain equality assertion.** Full diff - the
   reporter's explicit choice. Positional (not LCS-aligned) comparison, scoped down per
   Non-goals.
5. **Diff/assertion as new methods vs. extending `DataTableConverter` itself.** A new,
   sibling type `DataTableAssert` (`Editor/Discovery/DataTableAssert.cs`) - keeps
   `DataTableConverter` scoped to "table -> typed data" (ADR 0018) and `DataTableAssert` scoped
   to "is this table equal to this data," reusing `DataTableConverter`'s column-matching helpers
   (`Normalize`, `PropertiesByNormalizedName<T>`) by widening their visibility from `private` to
   `internal` rather than duplicating them.

## Decisions

### `ValueCoercion` (`Editor/Discovery/ValueCoercion.cs`, internal)

```csharp
internal static class ValueCoercion
{
    public static object ChangeType(string raw, Type target);
}
```

- `Nullable<T>`: empty/null `raw` -> `null`; otherwise recurse with `Nullable.GetUnderlyingType(target)`.
- `enum` target: case-insensitive match against `Enum.GetNames(target)`; no match throws
  `FormatException` naming `raw`, the enum type, and every valid value (comma-separated) - deliberately
  `FormatException`, not a new exception type, so it's caught for free by both call sites' existing
  `catch (... or FormatException or ...)` clauses (ADR 0012: one failure surface, no new plumbing).
- `Guid` target: `Guid.Parse(raw)` - already throws `FormatException` on bad input, nothing extra needed.
- Anything else: `Convert.ChangeType(raw, target, CultureInfo.InvariantCulture)`, byte-for-byte the
  existing fallback - every current built-in/unregistered-type behavior is unchanged.
- Call sites: `ArgumentExtractor.Convert`'s final-line fallback, and `DataTableConverter.AssignCell`'s
  `else` branch (the no-registered-converter path) - both one-line swaps, no other change.

### Anonymous parameter type and new numeric built-ins (`StepPatternCompiler.BuiltInParameterTypeRegistry`)

Four entries added to `_parameterTypes`/`_builtInNames`:

| Name | Regex | .NET type | `UseForSnippets` |
|---|---|---|---|
| `""` (anonymous, `{}`) | `ParameterTypeConstants.AnonymousParameterRegex` (`.*`) | `object` | `false` |
| `long` | `ParameterTypeConstants.IntParameterRegexps` (same as `{int}`) | `long` | `false` |
| `double` | `ParameterTypeConstants.FloatParameterRegexpsEn` (same as `{float}`) | `double` | `false` |
| `byte` | `ParameterTypeConstants.IntParameterRegexps` (same as `{int}`) | `byte` | `false` |

- The vendored library requires the *exact* name `""` (empty string) to parse `{}` as the
  anonymous placeholder - confirmed directly against `CucumberExpressions.dll`: an empty
  registry throws `UndefinedParameterTypeException` for `""` on `{}`, and registering a type
  named `""` with `AnonymousParameterRegex` makes `{}` compile and capture successfully.
- `UseForSnippets: false` for all four, matching `{word}`'s existing precedent: `{int}`/`{float}`
  stay the only numeric types `CucumberExpressionGenerator` (used by
  `MissingStepSnippetGenerator`) can suggest for a missing step's literal text - confirmed
  against the vendored generator directly: it enumerates every *combination* of matching,
  `UseForSnippets`-eligible types for a literal and the snippet generator takes the first one, in
  registry order; keeping the new types ineligible means an existing missing-step snippet
  suggestion for a numeric literal is unchanged (still `{int}`/`{float}`), not silently joined by
  a `{long}`/`{double}`/`{byte}` combinatorial alternative.
  table.
- No conversion-side change needed beyond registration: `object` target already round-trips a raw
  string via `Convert.ChangeType(raw, typeof(object), ...)` (confirmed: it returns the string
  unchanged, boxed as `object` - no special-casing required in `ValueCoercion`); `long`/`double`/
  `byte` already convert via the existing `Convert.ChangeType` fallback for a numeric string.
- `{double}` and `{float}` end up with an identical regex and target type (`double`) - a known,
  accepted duplication (see Non-goals); Cucumber-JVM's own `{float}`/`{double}` share a regex and
  differ only in declared precision, which Pickle's existing (already-shipped) `{float}` ->
  `double` mapping doesn't preserve either way.

### Automatic data-table binding (`ArgumentExtractor.Extract`)

A third branch in the existing trailing-parameter `if`/`else if` chain (after the existing
`PickleDataTable` and `string` checks), gated on `step.Table != null`:

```csharp
static bool IsAutoBindableTableType(Type t, out Type listElementType)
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
```

- `object` is explicitly excluded - it's the anonymous parameter type's target, not a table-shape
  request, and it has a parameterless constructor like any class, which would otherwise make it
  falsely "bindable."
- A plain value type (`int`, `bool`, a bare `enum`) is never `IsClass`, so a trailing value-type
  parameter combined with a table present still falls through to today's existing "captured N but
  declares M" mismatch - unchanged, not a new behavior.
- `List<T>`'s own element type is *not* pre-checked for a parameterless constructor here - if it
  lacks one, `typeof(DataTableConverter).GetMethod(nameof(DataTableConverter.ToList)).MakeGenericMethod(elementType)`
  throws `ArgumentException` (the `where T : new()` constraint violation), caught at the call site
  and rethrown as a named `PickleStepArgumentMismatchException` ("... bound to List<X>, but X has
  no public parameterless constructor") rather than the generic capture-count mismatch, since the
  author's intent (bind this table to a list of X) is clear even though it can't succeed.
- Binding itself: `MakeGenericMethod` + `Invoke` against `DataTableConverter.ToList<T>`/
  `ToObject<T>` (ADR 0018) - no new conversion logic, full reuse. A `TargetInvocationException`
  wrapping a `PickleDataTableConversionException` (malformed table, bad cell) is unwrapped via
  `ExceptionDispatchInfo.Capture(...).Throw()` and surfaces to the caller exactly as `DataTableConverter`
  built it - the row/column/value detail is not re-wrapped into a less specific mismatch message.

### `DataTableAssert` (`Editor/Discovery/DataTableAssert.cs`)

```csharp
public class PickleDataTableAssertionException : Exception { ... }

public static class DataTableAssert
{
    public static void AssertEquals(this PickleDataTable expected, PickleDataTable actual);
    public static void AssertEquals<T>(this PickleDataTable expected, IEnumerable<T> actual) where T : new();
}
```

- `AssertEquals(expected, actual)`: a cheap row-by-row, cell-by-cell `SequenceEqual` short-circuits
  to success with no allocation when the tables already match. On a mismatch, builds a
  column-aligned diff: a row present (unchanged) in both prints once with a two-space marker; a
  row at the same index with different cells prints twice - once prefixed `"- "` (the actual row)
  and once `"+ "` (the expected row), Cucumber-Ruby's own two-line convention for a changed row; a
  row only `expected` has (table is longer) prints once, prefixed `"+ "`; a row only `actual` has
  prints once, prefixed `"- "`. No column padding - each cell prints exactly as stored (`"-
  | sword | 1 |"`), so a diff line is an exact, direct function of its row's cells. Thrown as
  `PickleDataTableAssertionException` with the message `"Tables were not identical:\n" + <diff>`.
- `AssertEquals<T>(expected, actual)`: builds a same-shaped `PickleDataTable` from `actual` by
  reusing `expected`'s own header row and `DataTableConverter`'s existing column-matching
  (widened to `internal`): for each item and each expected header, the matched property's value
  is stringified (`Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""`); an expected
  header with no matching property on `T` renders as an empty cell (consistent with
  `DataTableConverter`'s already-lenient "unmatched is left/ignored" rule, ADR 0018 - not
  re-litigated here). Delegates to the raw `AssertEquals` overload above.
- `DataTableConverter.Normalize` and `PropertiesByNormalizedName<T>` change from `private` to
  `internal` - the only visibility change to that file; no behavior change.

## What's left to the builder

- Exact wording of `PickleDataTableAssertionException`'s message beyond the fixed
  `"Tables were not identical:\n"` prefix and the diff format's `"- "`/`"+ "`/`"  "` markers and
  `"| cell | cell |"` cell layout, which are fixed above.
- The new Unity-specific-parameter-types backlog card's exact title/body wording (board
  housekeeping, not implementation) - content and label per the plan's last task.
- Whether a single combined ADR or one ADR per sub-feature is clearer; the plan writes four
  (enum/Nullable/Guid conversion; the two new built-in-type additions together; automatic table
  binding; diff/assertion helpers), mirroring the one-ADR-per-feature granularity ADR 0014-0019
  already established, rather than one large ADR for the whole gap-analysis group.
