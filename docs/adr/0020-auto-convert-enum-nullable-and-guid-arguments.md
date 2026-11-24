# 0020. Auto-convert enum, Nullable<T>, and Guid step/table arguments

**Status:** Accepted
**Date:** 2026-11-24

## Context

`ArgumentExtractor.Convert` and `DataTableConverter.AssignCell` share the same fallback for a
captured step argument or table cell that has no registered custom parameter-type converter: a
plain `Convert.ChangeType(raw, target, CultureInfo.InvariantCulture)`. That throws for an `enum`
target (`Convert.ChangeType` cannot parse an enum from its member name) and for a `Nullable<T>`
target (it does not unwrap the nullable wrapper to convert against the underlying type). The only
existing workaround was registering a custom parameter type (ADR 0015) for every enum a project
wanted to accept as a step argument or table cell.

Enum arguments are common in game step definitions (`Given the door is <State>` where `State` is
`Open|Closed|Locked`), so this was real everyday friction, not a theoretical gap. Cucumber-JVM's
object mapper and Reqnroll both convert enums automatically out of the box, and neither call site
had any story for `Guid` either. This was found during the 2026-11-24 Cucumber/Reqnroll gap
analysis and flagged as cheap to fix and high value - a few extra conversion branches ahead of the
existing `Convert.ChangeType` fallback.

## Decision

A new internal helper, `ValueCoercion.ChangeType(string raw, Type target)`
(`Editor/Discovery/ValueCoercion.cs`), replaces the raw `Convert.ChangeType` call at both fallback
sites:

- `Nullable<T>`: empty/null `raw` converts to `null`; otherwise it recurses against
  `Nullable.GetUnderlyingType(target)`.
- `enum` target: a case-insensitive match against `Enum.GetNames(target)`. A bad value throws
  `FormatException` naming the raw text, the enum type, and every valid value
  (`"'{raw}' is not a valid value for enum {enumType.Name}. Valid values: {...}"`). `FormatException`
  was chosen deliberately over a new exception type, so it is caught for free by both call sites'
  existing `catch (... or FormatException or ...)` clauses (ADR 0012: one failure surface, no new
  plumbing).
- `Guid` target: `Guid.Parse(raw)`, which already throws `FormatException` on bad input with no
  extra handling needed.
- Anything else: `Convert.ChangeType(raw, target, CultureInfo.InvariantCulture)`, byte-for-byte the
  previous fallback - every existing built-in or unregistered-type behavior is unchanged.

Only the *no-custom-converter* fallback changed at each call site. The separate `Convert.ChangeType`
call that coerces an already-invoked custom converter's *result* (e.g. a `{color}` converter
returning a boxed value that still needs to reach a differently-typed parameter) was left
untouched at both sites - that is a different conversion problem (coercing a converter's output,
not raw captured text) and was explicitly out of scope.

The two call sites ended up asymmetric in one respect, which is worth recording precisely because
it was a deliberate mid-implementation ruling rather than an oversight:

- `DataTableConverter.AssignCell`'s fallback `catch` already appended `: {e.Message}` to its
  thrown `PickleDataTableConversionException` before this change - no change was needed there.
- `ArgumentExtractor.Convert`'s fallback `catch` originally just said "could not convert captured
  value \"{raw}\" to {target.Name}" with no further detail. For `ValueCoercion.ChangeType`'s new
  enum error, that would have discarded the exact "valid values" list the caller needs to fix a
  bad step - the enum error's whole value is in `e.Message`. The fallback `catch` was changed to
  append `: {e.Message}` to the thrown `PickleStepArgumentMismatchException`, matching
  `DataTableConverter`'s existing shape:
  `throw Mismatch(binding, step, $"could not convert captured value \"{raw}\" to {target.Name}: {e.Message}");`

## Consequences

- A step pattern or data-table column typed as an `enum`, a `Nullable<T>`, or `Guid` now converts
  automatically, with no custom parameter type required. A bad enum value reports every valid
  member name directly in the thrown exception's message, at both the step-argument and
  table-cell call sites.
- A pre-existing `DataTableConverter` test, `ToList_NoRegisteredConverterForThePropertyType_
  FallsBackToChangeTypeAndFailsLikeAnyUnregisteredEnum`, asserted the exact limitation this ADR
  removes (an unregistered enum column always throws). It was rewritten and renamed to
  `ToList_NoRegisteredConverterForThePropertyType_FallsBackToTheBuiltInEnumSupport`, now asserting
  the enum converts successfully instead of failing - a concrete before/after example of the
  behavior change.
- Known v1 limitation, carried over unchanged from before this change: coercing a *custom
  converter's result* (as opposed to raw captured/cell text with no converter at all) does not go
  through `ValueCoercion` - both call sites' other `Convert.ChangeType` call, for a converter's
  return value, is untouched. A custom converter that itself returns, say, a raw `string` where
  an enum property is expected still fails exactly as before; only the no-custom-converter
  fallback gained enum/`Nullable<T>`/`Guid` support.
- `TypeDescriptor.GetConverter` as one general-purpose fallback covering enum/`Nullable<T>`/`Guid`
  together was considered and rejected in favor of the explicit per-type branches above - an
  explicit decision, not an oversight.

## References

- `docs/superpowers/plans/2026-11-24-group-2-parameter-types-and-table-conversion.md`
- `docs/superpowers/specs/2026-11-24-group-2-parameter-types-and-table-conversion-design.md`
- Board card: `Pickle/boards/backlog/done/auto-convert-enums-nullable-types-and-guid-in-step-arguments.md`
- `Editor/Discovery/ValueCoercion.cs` (`ChangeType`, `ParseEnum`), `Editor/Discovery/
  ArgumentExtractor.cs` (`Convert`'s fallback `catch`), `Editor/Discovery/DataTableConverter.cs`
  (`AssignCell`'s `else` branch).
