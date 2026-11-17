# 0015. Support registering custom Cucumber Expression parameter types

**Status:** Accepted
**Date:** 2026-11-17

## Context

`StepPatternCompiler`'s parameter-type registry was a private, hardcoded class that exposed only
the built-in types (`{int}`, `{float}`, `{word}`, `{string}`). A step such as
`Given the light turns {color}` could not be written as a Cucumber Expression. The only option was
a raw regex capture, with the string converted by hand inside the step method.

Investigating this showed a larger gap than a missing registration API. The vendored Cucumber
Expressions library's `IParameterType` carries no converter at all. Its `ParameterType` field is
read in one place, `MissingStepSnippetGenerator`, to suggest a C# signature for a missing step.
String-to-value conversion happens in `ArgumentExtractor.Convert`, which calls
`System.Convert.ChangeType` against the step method's declared parameter type and never consults
the matched parameter type's name. Registering `{color}` with a correct regex would still fail at
runtime, because `Convert.ChangeType("red", typeof(Color), ...)` cannot parse an enum. A working
implementation needed a converter hook threaded into `ArgumentExtractor`, not only a registry of
regexes.

## Decision

Custom parameter types live in one process-wide, additive registry inside `StepPatternCompiler`.
Two registration paths feed the same `Register` method:

- **Attribute:** `[ParameterType(name, pattern)]` on a `static` method that takes one `string` and
  returns a non-`void` type. It is discovered by assembly scanning, like `[Given]`. A method with
  the wrong shape, or whose registration conflicts (a built-in name, or a different pattern/source
  already registered under the same name), is recorded in the registry's invalid-definitions list
  rather than thrown - one bad definition must not abort the whole assembly's scan.
  `PickleFeatureRun.For` logs each recorded entry via `Debug.LogError` once scanning finishes, so it
  is still visible rather than silently discarded.
- **Static call:** `ParameterTypes.Register<T>(name, pattern, converter)`, for registration that
  does not fit the scan model. Unlike the attribute path, a conflict here throws
  `PickleParameterTypeConflictException` synchronously to the caller, since there is no scan to
  protect.

Scanning runs before step and hook scanning for the same assemblies, so every step pattern compiles
against a registry that already contains every custom type. `Register` applies these rules:

- A built-in name (`int`, `float`, `word`, `string`) is rejected with a named error. Built-ins
  cannot be overridden.
- Re-registering the same `(name, pattern, converter source)` is idempotent. A re-scan is normal,
  because each distinct test assembly builds its own registry instance and every assembly includes
  Pickle's shared built-ins assembly.
- Registering an already-taken custom name with a different pattern or converter throws
  immediately.
- Custom types are always excluded from missing-step snippet generation.
- The registry state is cleared on domain reload with `[ClearCacheBetweenCodeLoads]`, as
  `PickleFeatureRun.Cache` is (ADR 0001).

Conversion is extended, not replaced. `ArgumentExtractor` looks up a converter for each captured
parameter type name. If one is registered, it invokes the converter. The result is used directly
when it is assignable to the step method's parameter type, and otherwise goes through
`Convert.ChangeType`. Captures with no registered converter (built-ins and raw-regex captures) use
`Convert.ChangeType` exactly as before.

A `[Given]` pattern that references an undefined custom name fails with the vendored library's
`UndefinedParameterTypeException`. `StepRegistry`'s existing per-method isolation records it in
`InvalidDefinitions`. No new failure path was added for this case.

Single-value, one-pattern-per-type registration was chosen for v1. The vendored `RegexStrings`
array, which built-ins use for locale variants, is not exposed. Per-test-assembly scoped registries
were considered and rejected. `StepAttribute.Compiled` is a lazily memoized, assembly-agnostic
property, so scoping would require a signature change through already-stable compilation code, for
a collision nothing in scope asked to guard against.

## Consequences

- Existing steps and built-in parameter types are unaffected. Every built-in name keeps its
  meaning, and every existing call site compiles unchanged.
- A custom type can be used directly in a step pattern and receive a typed parameter. A
  hand-rolled regex-and-convert body is no longer needed.
- Registration is one process-wide, additive set of names. Two unrelated assemblies that register
  the same custom name with different patterns or converters conflict, not per-assembly isolation.
  The direct-call path (`ParameterTypes.Register<T>`) throws synchronously to its caller; the
  attribute path instead records the conflict in `InvalidDefinitions` and relies on
  `PickleFeatureRun.For` logging it via `Debug.LogError`, since one bad attribute definition must
  not abort the whole assembly's scan. This is accepted for v1.
- Known v1 limitation: a malformed `[ParameterType]` is recorded in its own registry's
  invalid-definitions list, and its effect appears in a different place. Each `[Given]` step that
  references the name fails with "undefined parameter type", with no reference to the root cause.
  The reported message does not connect the two. Linking them would make `StepRegistry` depend on
  `ParameterTypeRegistry`'s invalid list. That dependency was out of scope for this change and is
  deferred to a future change if it proves a problem in practice.
- Only one pattern per custom type is supported. Alternative regexes per type are deferred.
- Overriding a built-in type is not supported. Pickle does not offer a way to replace `{int}` and
  the others.

## References

- `docs/superpowers/specs/2026-11-17-custom-parameter-types-design.md`
- Board card: `Pickle/boards/backlog/in-progress/support-registering-custom-cucumber-expression-parameter-types.md`
- `Editor/Parsing/StepPatternCompiler.cs` (`Register`, `TryGetConverter`),
  `Editor/Discovery/ParameterTypeRegistry.cs` (`ParameterTypeRegistry`, `ParameterTypes`),
  `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun.For` scan ordering).
