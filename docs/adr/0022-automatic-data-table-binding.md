# 0022. Automatically bind a step's data table to a typed trailing parameter

**Status:** Accepted
**Date:** 2026-11-24

## Context

Data table conversion (ADR 0018) existed as `ToList<T>`/`ToObject<T>` extension methods, called
manually from inside a step method's body on the raw `PickleDataTable` trailing parameter, with
`[TableColumn]` for header overrides. There was no way for a step to simply declare a typed
trailing parameter (e.g. `List<Item> items`) and have Pickle bind the table to it automatically,
the way Cucumber's `@DataTableType` transformers or Reqnroll's `CreateSet<T>`-on-parameter-binding
do. This was not a missing capability so much as a missing convenience: everything `ToList<T>`/
`ToObject<T>` already did was reachable, just one explicit method call away inside the step body
instead of being inferred from the parameter's declared type.

ADR 0018 had explicitly deferred exactly this ("automatic binding of a typed trailing parameter
was considered and rejected: it would have meant changing `ArgumentExtractor`'s already-tested
trailing-parameter logic for a convenience the manual call achieves just as well"). That rejection
was revisited for this card because it asks for exactly that, and the existing trailing-parameter
block in `ArgumentExtractor.Extract` is an `if`/`else if` chain that a third branch extends
without disturbing the first two (`PickleDataTable`, `string`) - the "rejected" cost in ADR 0018
was about scope creep in that PR, not a structural problem with the idea.

## Decision

`ArgumentExtractor.Extract`'s existing trailing-parameter `if`/`else if` chain gained a third
branch, gated on `step.Table != null`, after the existing `PickleDataTable` and `string` checks:

```csharp
else if (step.Table != null && IsAutoBindableTableType(last, out var listElementType))
{
    hasTrailing = true;
    trailing = BindTable(binding, step, last, listElementType, step.Table);
}
```

`IsAutoBindableTableType` decides whether a trailing parameter type is eligible:

```csharp
private static bool IsAutoBindableTableType(Type t, out Type listElementType)
{
    listElementType = null;
    if (t == typeof(PickleDataTable) || t == typeof(string) || t == typeof(object))
        return false;

    Type candidate;
    if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
    {
        listElementType = t.GetGenericArguments()[0];
        candidate = listElementType;
    }
    else if (t.IsClass && !t.IsAbstract)
    {
        candidate = t;
    }
    else
    {
        return false;
    }

    // A candidate that HAS a usable constructor (every value type trivially does; a class needs an
    // explicit public parameterless one) but has no settable property to receive any table data would
    // otherwise bind "successfully" into a silently all-default instance (List<int>, List<SomeEnum>,
    // Dictionary<string,string>) - reject that case here rather than let BindTable produce wrong data.
    // A candidate with NO usable constructor (e.g. a class with only a parameterized ctor, or `string`,
    // which has none) is still reported bindable here - BindTable's own MakeGenericMethod call surfaces
    // that case as a named constructor-violation mismatch instead. For a List<T> element this exactly
    // preserves the pre-existing behavior; a bare class with no parameterless constructor now reaches
    // this same named error too, where it previously fell through to the generic capture-count
    // mismatch - an improvement (a clearer, named error), not a regression, just not separately tested.
    var hasUsableConstructor = candidate.IsValueType || candidate.GetConstructor(Type.EmptyTypes) != null;
    var hasSettableProperty = candidate.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Any(p => p.GetSetMethod() != null && p.GetIndexParameters().Length == 0);

    return !hasUsableConstructor || hasSettableProperty;
}
```

- `PickleDataTable` and `string` are excluded because they are already handled by the two earlier
  branches in the same chain (the raw-table and doc-string conventions).
- `object` is explicitly excluded too, separately from the other two: it is the anonymous
  parameter type's target (ADR 0021), not a table-shape request, and it has a public parameterless
  constructor like any class, which would otherwise make it falsely "bindable" and swallow a
  trailing `object` parameter that was never meant to receive a table.
- A bare value type (`int`, `bool`, an unregistered `enum`) is never `IsClass`, so a trailing one
  combined with a table present falls through to the existing "captured N but declares M"
  capture-count mismatch, unchanged from before this ADR - excluding value types from the
  *plain-class* branch preserves that pre-existing behavior; it is not because a value type is
  incapable of carrying `[TableColumn]`-annotated properties (it is - `ToList<T>`/`ToObject<T>`,
  ADR 0018, already support struct targets).
- A later, separate check rejects a candidate (list-element or plain-class) that has a usable
  constructor but zero settable, non-indexed public properties - without it, `List<int>`,
  `List<SomeEnum>`, and `Dictionary<string, string>` would all auto-bind "successfully" into a
  silently all-default instance, since every value type trivially satisfies `where T : new()` and
  `Dictionary<,>` has a public parameterless constructor. A candidate with no usable constructor at
  all (a class with only a parameterized constructor, or `string`, which has none) still reports as
  bindable here, so `BindTable`'s existing `MakeGenericMethod` constraint-violation handling
  surfaces it as a named error instead of this check silently swallowing it.
- A closed `List<T>` is bound via `DataTableConverter.ToList<T>`; any other eligible class is
  bound via `DataTableConverter.ToObject<T>` (ADR 0018) - both reflectively invoked through
  `MakeGenericMethod` + `Invoke`, since `ArgumentExtractor` only knows the target type as a
  runtime `Type` from `ParameterInfo.ParameterType`, not a compile-time generic argument.
  `List<T>`'s own element type is not pre-checked for a parameterless constructor before the
  reflective call; if it lacks one, `MakeGenericMethod` throws `ArgumentException` (the
  `where T : new()` constraint violation), caught at the call site in `BindTable` and rethrown as
  a named `PickleStepArgumentMismatchException` ("the method expects a data table bound to
  {targetDescription}, but {badType.Name} has no public parameterless constructor") rather than the
  generic capture-count mismatch, since the author's intent (bind this table to a list of X) is
  clear even though it cannot succeed. `targetDescription` renders a closed `List<T>` as
  `List<ElementName>` (not the unhelpful `` List`1 `` a bare `Type.Name` would give) - otherwise
  it's just `targetType.Name`.
- A `PickleDataTableConversionException` from the underlying `ToList`/`ToObject` call (a malformed
  table, or a bad cell value) is unwrapped from the `TargetInvocationException` via
  `ExceptionDispatchInfo.Capture(e.InnerException).Throw()` and surfaces to the caller exactly as
  `DataTableConverter` built it, rather than being wrapped a second time in a generic mismatch
  message - the table-conversion error already names the row, column, and value, which a second
  wrapping would only bury.

## Consequences

- A step method can declare a plain class or a closed `List<T>` as its trailing parameter (instead
  of only `PickleDataTable`/`string`) and have the step's table bound to it automatically, with no
  change to the manual `ToList<T>`/`ToObject<T>` call shape from ADR 0018 - this is purely
  additive, and every existing step keeps compiling and behaving unchanged.
- `object` and any bare value type are deliberately excluded from auto-binding, by design rather
  than by oversight: `object` because it already means something else (the anonymous parameter
  type's target), and a bare value type (including an enum) because excluding it preserves the
  existing behavior of a bare `int`/enum trailing parameter - today's capture-count mismatch,
  table or not - rather than silently starting to treat it as a table-shape request. This is not
  about `[TableColumn]`: a struct can carry `[TableColumn]`-annotated properties just as a class
  can, and `DataTableConverter`/ADR 0018 already support struct targets.
- This creates a known, accepted asymmetry: `List<StructItem>` (a struct element type) DOES
  auto-bind, since the `List<T>` branch of `IsAutoBindableTableType` has no `IsClass` restriction
  on its element type, but a bare `StructSettings` trailing parameter does NOT auto-bind, since the
  plain-type branch requires `t.IsClass`, which is false for a struct - even though
  `table.ToObject<StructSettings>()` works perfectly well when called manually. This is accepted as
  a minor, non-blocking asymmetry for a future card to revisit if it matters in practice.
- No new conversion logic was introduced - binding reuses `DataTableConverter.ToList<T>`/
  `ToObject<T>` verbatim via reflection, so any future change to column matching, `[TableColumn]`
  overrides, or per-cell coercion (ADR 0018, ADR 0020) applies identically whether a step calls
  the extension method manually or binds automatically.

## References

- `docs/superpowers/plans/2026-11-24-group-2-parameter-types-and-table-conversion.md`
- `docs/superpowers/specs/2026-11-24-group-2-parameter-types-and-table-conversion-design.md`
- Board card: `Pickle/boards/backlog/done/bind-data-tables-to-typed-step-parameters-automatically.md`
- `Editor/Discovery/ArgumentExtractor.cs` (`Extract`'s trailing-parameter chain,
  `IsAutoBindableTableType`, `BindTable`), `Editor/Discovery/DataTableConverter.cs` (`ToList`,
  `ToObject`, reused unchanged).
