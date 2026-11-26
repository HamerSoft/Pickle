# 0021. Add the anonymous ({}) and long/double/byte built-in parameter types

**Status:** Partially superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md) (only the "Unity-specific parameter types were deliberately kept out of this ADR's scope" consequence; the four built-ins this ADR adds are unchanged and still Accepted)
**Date:** 2026-11-24

## Context

`StepPatternCompiler.BuiltInParameterTypeRegistry` only defined `{int}`, `{float}` (mapped to
`double`), `{word}`, and `{string}`. Two gaps against the standard Cucumber Expressions built-ins
and Cucumber-JVM's own set were found during the 2026-11-24 gap analysis:

- `{}` - the anonymous parameter type, which matches any text with no type conversion
  (equivalent to a plain regex capture group). This is the standard "I don't care what this is,
  give me the raw text" escape hatch in every other Cucumber Expressions implementation, and
  using `{}` in a step pattern against the pre-change registry most likely threw
  `UndefinedParameterTypeException`.
- `{long}`, `{double}`, `{byte}` - present in Cucumber-JVM's built-ins (alongside `{short}`,
  `{bigdecimal}`, `{biginteger}`, which were explicitly dropped as having no obvious .NET
  equivalent worth matching). Lower priority than `{}`, since a project needing a `long` argument
  could already use `{int}` (if it fit) or a custom parameter type (ADR 0015).

## Decision

Four entries were added to `BuiltInParameterTypeRegistry`'s `_parameterTypes` list and
`_builtInNames` set:

| Name | Regex | .NET type | `UseForSnippets` |
|---|---|---|---|
| `""` (anonymous, `{}`) | `ParameterTypeConstants.AnonymousParameterRegex` | `object` | `false` |
| `long` | `ParameterTypeConstants.IntParameterRegexps` (same as `{int}`) | `long` | `false` |
| `double` | `ParameterTypeConstants.FloatParameterRegexpsEn` (same as `{float}`) | `double` | `false` |
| `byte` | `ParameterTypeConstants.IntParameterRegexps` (same as `{int}`) | `byte` | `false` |

- `{}` resolves to `object`, not `string` - settled directly with the reporter, since `{string}`
  already covers the quoted-text case and `object` better signals "no conversion happened."
- The vendored Cucumber Expressions library requires the *exact* name `""` (empty string) to
  parse `{}` as the anonymous placeholder, confirmed directly against `CucumberExpressions.dll`:
  an empty registry throws `UndefinedParameterTypeException` for `""` on `{}`, and registering a
  type named `""` with `AnonymousParameterRegex` makes `{}` compile and capture successfully.
- All four new entries have `UseForSnippets: false`, matching `{word}`'s existing precedent.
  `{int}`/`{float}` stay the only numeric types `CucumberExpressionGenerator` (used by
  `MissingStepSnippetGenerator`) can suggest for a missing step's literal text - confirmed
  directly against the vendored generator: it enumerates every combination of matching,
  `UseForSnippets`-eligible types for a literal, and the snippet generator takes the first one in
  registry order. Keeping the new types ineligible means an existing missing-step snippet
  suggestion for a numeric literal stays `{int}`/`{float}`, not silently joined by a
  `{long}`/`{double}`/`{byte}` combinatorial alternative.
- No conversion-side change was needed beyond registration. `object` already round-trips a raw
  string via `Convert.ChangeType(raw, typeof(object), ...)` (confirmed: it returns the string
  unchanged, boxed as `object`), and `long`/`double`/`byte` already convert through the existing
  `ValueCoercion`/`Convert.ChangeType` fallback (ADR 0020) for a numeric string, with no
  special-casing required.
- `TypeDescriptor.GetConverter` as a general-purpose fallback, and the JVM-only `{short}`/
  `{bigdecimal}`/`{biginteger}` types, were explicitly dropped by the reporter rather than
  deferred as an open question.

## Consequences

- `{}` is now usable in any step pattern as a raw, untyped capture, matching every other Cucumber
  Expressions implementation's standard built-in.
- `{long}`, `{double}`, and `{byte}` are usable directly in step patterns without a custom
  parameter type registration.
- Known, accepted duplication: `{double}` and `{float}` end up with an identical regex
  (`FloatParameterRegexpsEn`) and target type (`double`) - two different pattern names that behave
  identically. This was accepted rather than fixed because changing `{float}`'s existing (if
  slightly misleading) mapping to `double` would be a breaking change to already-shipped behavior;
  `{double}` was added alongside it with the same regex and target type instead of giving `{float}`
  a narrower `float` mapping. Cucumber-JVM's own `{float}`/`{double}` share a regex too and differ
  only in declared precision, which Pickle's mapping doesn't preserve either way.
- Unity-specific parameter types (`{vector3}`, `{color}`, ...) were deliberately kept out of this
  ADR's scope - raised by the reporter while deciding this card, and split into its own backlog
  card since it needs a project-supplied conversion rather than a built-in, and is a different
  audience judgment call.

## References

- `docs/superpowers/plans/2026-11-24-group-2-parameter-types-and-table-conversion.md`
- `docs/superpowers/specs/2026-11-24-group-2-parameter-types-and-table-conversion-design.md`
- Board cards: `Pickle/boards/backlog/done/add-the-anonymous-parameter-type.md`,
  `Pickle/boards/backlog/done/add-more-built-in-cucumber-expression-parameter-types.md`
- `Editor/Parsing/StepPatternCompiler.cs` (`BuiltInParameterTypeRegistry._parameterTypes`,
  `_builtInNames`).
