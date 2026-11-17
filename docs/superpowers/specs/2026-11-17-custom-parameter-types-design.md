---
title: Support registering custom Cucumber Expression parameter types
date: 2026-11-17
reporter: Ruben Hamers
status: design
---

# Support registering custom Cucumber Expression parameter types

## Intent and why

From `Pickle/boards/backlog/in-progress/support-registering-custom-cucumber-expression-parameter-types.md`:
`StepPatternCompiler`'s parameter-type registry is a private, hardcoded class exposing only the
built-in types (`{int}`, `{float}`, `{word}`, `{string}`). A team wanting a step like
`Given the light turns {color}` is stuck writing a raw regex capture and converting the string
by hand inside the step method, instead of getting a strongly-typed parameter the way `{int}`
already works.

**Checked directly - the gap is bigger than "no registration API":** the vendored Cucumber
Expressions library's `IParameterType` (`RegexStrings`, `Name`, `ParameterType`, `Weight`,
`UseForSnippets`) carries no converter/transform function at all - its `ParameterType` field is
read in exactly one place, `MissingStepSnippetGenerator`, to suggest a C# signature for a
missing step. Actual string-to-value conversion happens in `ArgumentExtractor.Convert` via a
blind `System.Convert.ChangeType(raw, target, ...)` against whatever .NET type the step
*method's own parameter* declares - it never consults the matched parameter type by name.
Registering `{color}` today, even with a perfect regex, would still throw at runtime:
`Convert.ChangeType("red", typeof(Color), ...)` cannot parse an enum from a string. A real
implementation needs a converter hook threaded into `ArgumentExtractor`, not just a registry of
regexes.

## Goals

- A consumer can define a named, typed Cucumber Expression parameter type two ways:
  - **Attribute**, discovered by assembly scanning the same way `[Given]`/`[BeforeScenario]`
    already are: `[ParameterType("color", @"red|green|blue")]` on a static method taking one
    `string` and returning the target type.
  - **Static call**, for registration that doesn't fit the scan model (e.g. conditional,
    from an `[InitializeOnLoadMethod]`): `ParameterTypes.Register<T>(name, pattern, converter)`.
  - Both feed the same underlying registry through the same validation and conversion path -
    two discovery mechanisms, one real implementation.
- `{color}` (or any registered name) in a step pattern compiles via the vendored library exactly
  like a built-in type, and a step method parameter typed `Color` receives the converter's
  return value - not a blind `Convert.ChangeType` attempt.
- Registering an existing built-in name (`int`, `float`, `word`, `string`) is a loud, named
  error, not a silent redefinition - every existing step using a built-in keeps meaning exactly
  what it means today.
- A malformed `[ParameterType]`-attributed method (wrong shape, duplicate name) does not abort
  the assembly scan - recorded and reported the same way `StepRegistry.InvalidDefinitions`
  already handles a malformed `[Given]` pattern, isolating one bad definition to one failure.

## Non-goals

- No per-test-assembly-scoped parameter-type registries. The vendored library's registry is a
  single object `StepPatternCompiler.Registry` that `StepAttribute` reads from a lazily-memoized,
  assembly-agnostic `Compiled` property - there is no "which test assembly is compiling me right
  now" context available to thread a scoped registry through without rewriting that lazy
  self-compile mechanism, and no part of this card asks for that isolation. One process-wide,
  additive registry (loud on any name collision, built-in or custom) covers every case the card
  describes.
- No multiple alternative regexes per custom type (the vendored `IParameterType.RegexStrings` is
  an array, used by the built-ins for locale variants). One pattern per registration for now.
- No overriding a built-in parameter type.

## Approaches considered

1. **Per-test-assembly scoped registries**, folded into `PickleFeatureRun.For`'s existing
   `StepAndHookRegistries` cache alongside `StepRegistry`/`HookRegistry`. More correct for the
   narrow edge case of two different test assemblies registering the same custom name for
   different things - but `StepAttribute.Compiled` has no notion of which assembly is compiling
   it; supporting this would mean removing its lazy self-compile memoization and having
   `StepRegistry.ScanAssembly` call `StepPatternCompiler.CompileStep` with an explicit
   per-assembly registry itself - a real signature change rippling through already-stable,
   already-tested machinery, for a collision nobody asked to guard against. Rejected as
   overbuilt for a card the reporter themselves called "the least urgent of three."
2. **One shared, process-wide registry, additive only, loud on any name collision** - chosen.
   `StepPatternCompiler.Registry`'s existing shape (a single object `StepAttribute` already reads
   from) is kept exactly as-is; the built-in registry gains a `Register` capability instead of
   being replaced. Zero changes to `StepPatternCompiler.CompileStep`'s signature,
   `StepAttribute`'s lazy compile, or any existing call site. The one real risk (two unrelated
   registrations picking the same custom name) is covered by making every registration path -
   attribute scan and direct call alike - reject a duplicate name immediately and loudly, the
   same `Register` method decides built-in-name and duplicate-custom-name rejection in one place.
3. **Unify built-in types onto the new converter path too** (re-register `{int}`/`{float}`/etc.
   with explicit converter functions matching their current implicit `ChangeType` behavior).
   Rejected - touches the already-stable built-in path for no requested benefit; `ArgumentExtractor`
   falls back to today's `ChangeType` behavior for any name with no registered converter, which
   covers every built-in and every raw-regex capture exactly as today, unchanged.

## Decisions

### One registry, two registration paths, one `Register` method

`StepPatternCompiler.Registry`'s current hardcoded `BuiltInParameterTypeRegistry` gains a
`Register(string name, string pattern, Func<string, object> converter)` method (internal - not
part of the vendored `IParameterTypeRegistry` interface, which stays untouched) that:

- Throws immediately if `name` is one of the four built-in names.
- **Is idempotent, not a loud failure, when the exact same `(name, pattern, converter source)`
  is registered again** - `PickleFeatureRun.For` builds a *fresh* `ParameterTypeRegistry`
  instance per distinct test assembly (mirroring `StepRegistry`/`HookRegistry`), and
  `StepAssembliesFor` always includes Pickle's own shared built-ins assembly in every call
  (`Editor/Execution/GherkinSuiteAttribute.cs`'s `StepAssembliesFor`) - so a `[ParameterType]`
  defined anywhere commonly-referenced gets re-scanned, and re-`Register`ed against the one
  shared singleton (see below), every time a *second* test assembly is first touched. That is a
  legitimate re-scan, not a mistake, and must not throw. "Same converter source" is the
  attribute method's `MethodInfo` for the attribute path, or reference-equality of the
  `Func<string, object>` wrapper for the static-call path (a consumer calling `Register` twice
  with a *new* lambda for the same name is a real duplicate, by design - lambdas aren't expected
  to be re-registered idempotently the way a re-scanned attribute is).
- Otherwise - a genuinely different pattern or converter under an already-taken custom name -
  throws immediately. A direct, deliberate consumer action (or a second, conflicting
  `[ParameterType]` definition) deserves a loud failure at the point of conflict.
- A valid, new registration stores a Pickle-owned `IParameterType` implementation that also
  carries the converter, keyed by name. `StepPatternCompiler` exposes
  `internal static bool TryGetConverter(string name, out Func<string, object> converter)`,
  delegating to that same keyed store - `ArgumentExtractor` calls this, not the vendored
  `IParameterTypeRegistry` interface (which has no converter member to expose), and
  `StepPatternCompiler.Registry`'s own declared type stays the vendored interface unchanged, for
  the vendored library's own needs (`CucumberExpression`'s constructor,
  `CucumberExpressionGenerator` in `MissingStepSnippetGenerator`).
- `UseForSnippets` is always `false` for a custom-registered type (regardless of what the
  static-call API or attribute could theoretically be given to set) - letting a custom type's
  regex compete to describe *unrelated*, unannotated missing-step text in
  `MissingStepSnippetGenerator`'s auto-generated suggestions is a cross-feature side effect
  nothing in this card's scope asks for; only the four built-ins participate in snippet
  generation.
- **Reset on domain reload:** the registry's dedup/registration state needs the same
  `[ClearCacheBetweenCodeLoads]` treatment `PickleFeatureRun.Cache` already has (CoreCLR does not
  reset static state on recompile the way Mono's domain reload does - ADR 0001), both for
  parity with the existing cache and so a test suite can reset registrations between cases the
  same way `HookRegistryTests`/`StepRegistryTests` already rely on fresh instances per test
  (this registry, being the one genuinely process-wide static piece of state this feature adds,
  is the one place that same concern applies to a *singleton* rather than a per-instance
  registry).

**Attribute path:** `[ParameterType(string name, string pattern)]`
(`AttributeUsage(AttributeTargets.Method)`), lives in `HamerSoft.Pickle.Editor.Discovery`
alongside `[Given]`/`[BeforeScenario]`. Discovered by a new `ParameterTypeRegistry` class (same
shape as `StepRegistry`/`HookRegistry`: `ScanAssembly`/`ScanType` via
`AssemblyScanning.ScanAssemblyMethods`, so `[PickleIgnore]`/`[PickleDisabled]` exclusion and the
production-registry-scoping guard from ADR 0009 apply to parameter-type methods for free). The
attributed method must be `static`, take exactly one `string` parameter, and return a non-`void`
type - a converter is a pure transform, not a DI-resolved step; a shape violation is recorded in
a new `InvalidDefinitions`-equivalent list on `ParameterTypeRegistry`, mirroring
`StepRegistry.InvalidDefinitions`, instead of aborting the scan. A validly-shaped method is
wrapped as `raw => method.Invoke(null, new object[] { raw })` and passed to the same `Register`
call the static API uses.

**Static-call path:** `public static void ParameterTypes.Register<T>(string name, string
pattern, Func<string, T> converter)`, a small public static class
(`HamerSoft.Pickle.Editor.Parsing.ParameterTypes` or `Discovery`, builder's call) wrapping the
typed converter as `raw => (object)converter(raw)` before calling the same `Register`.

**Scan ordering:** `PickleFeatureRun.For(testAssembly)` scans `ParameterTypeRegistry` across
`StepAssembliesFor(testAssembly)` *before* scanning `StepRegistry`/`HookRegistry` for the same
assemblies, so every `[Given]`/`[When]`/`[Then]` pattern compiles against a registry that already
has every custom type registered - `StepAttribute.Compiled`'s existing lazy-compile mechanism is
untouched; it just now sees a richer registry by the time anything first reads `Compiled`. This
new scan call is added **inside** `PickleFeatureRun.For`'s existing `lock (CacheLock)` block,
alongside today's `registry.ScanAssembly`/`hooks.ScanAssembly` calls - not a separate pass taken
outside it - so two test assemblies first touched on different threads stay serialized through
the same lock that already protects the shared cache, and the parameter-type singleton's
`Register` calls are never raced.

### Conversion: a converter lookup, falling back to today's behavior

`ArgumentExtractor.Convert` gains a lookup: if `binding.ParameterTypeNames[i]` names a
registered *custom* type (`StepPatternCompiler.TryGetConverter`, above), invoke its converter
with the raw captured string. If the result is already assignable to the step method's declared
parameter type (`parameterType.IsInstanceOfType(result)`), use it directly; otherwise attempt
`System.Convert.ChangeType(result, parameterType, ...)` as a secondary coercion - the same
numeric-widening tolerance (`int` converter result into a `long` parameter, say)
`ArgumentExtractor` already extends to every built-in conversion today, so a custom converter
isn't held to a stricter standard than a built-in one. A converter that throws, or whose result
fails both the direct-assignability check and that coercion, reports through the existing
`PickleStepArgumentMismatchException` path, the same as a failed `ChangeType` does today. For
every other case - a built-in name, or a raw-regex capture with no parameter type name at all -
conversion is **exactly** `System.Convert.ChangeType` as today, unchanged.

### An undefined custom type surfaces through the existing mechanism, not a new one

If a `[Given]` pattern references `{color}` and `color` was never successfully registered (typo,
or its own `[ParameterType]` definition was itself invalid and skipped), the vendored library
throws its own `UndefinedParameterTypeException` from inside `StepAttribute.Compiled` -
`StepRegistry.ScanMethod`'s existing try/catch already catches this and records it in
`StepRegistry.InvalidDefinitions` exactly like any other malformed pattern. No new exception
type is needed for this path; the existing "one broken step definition, one recorded failure,
scan carries on" behavior (ADR 0007's isolation principle) covers it for free.

**Known limitation, accepted for v1:** when the *root cause* is a malformed `[ParameterType]`
definition (recorded in `ParameterTypeRegistry`'s own invalid-definitions list) and the
*symptom* is an unrelated-looking `UndefinedParameterTypeException` against every `[Given]` step
that referenced the name, nothing connects the two in the reported message - a consumer sees
"undefined parameter type 'color'" on their step, not "because `[ParameterType(\"color\", ...)]`
on `ColorSteps.ParseColor` itself failed to register: <reason>." Folding the root cause into the
step's own exception message would mean `StepRegistry` reading `ParameterTypeRegistry`'s invalid
list, a cross-registry dependency this card's scope doesn't need yet. Acceptable for now; a
future card can thread the two together if it turns out to matter in practice.

## What's left to the builder

- Exact namespace/file for `ParameterTypes` (the static-call API) and `ParameterTypeRegistry`
  (the attribute-scanning counterpart to `StepRegistry`/`HookRegistry`) - `Discovery` matches
  where the sibling registries live; `Parsing` matches where `StepPatternCompiler` itself lives.
  Either is defensible; pick one and keep both new types together.
- Exact wording of the "built-in name" and "duplicate custom name" exception messages.
- Whether a dedicated ADR is warranted for this (a new public attribute plus a new public static
  API) - past comparable changes (ADR 0010, ADR 0014) suggest yes.
