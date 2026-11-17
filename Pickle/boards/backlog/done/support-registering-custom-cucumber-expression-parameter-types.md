---
title: Support registering custom Cucumber Expression parameter types
reporter: Ruben Hamers
priority: low
---

## Behaviour

`StepPatternCompiler.cs`'s parameter-type registry is a private, hardcoded class:

```csharp
private static readonly IParameterTypeRegistry Registry = new BuiltInParameterTypeRegistry();
...
private sealed class BuiltInParameterTypeRegistry : IParameterTypeRegistry
```

Real Cucumber Expressions support registering your own named parameter types (e.g. `{color}`
mapping to a `Color` enum, with its own regex and conversion function) via a
`ParameterTypeRegistry.defineParameterType`-style API. Pickle only exposes the built-in types
(`{int}`, `{float}`, `{string}`, etc. - whatever `BuiltInParameterTypeRegistry` already defines).
A team wanting a step like `Given the light turns {color}` is stuck writing a raw regex capture
and converting the string themselves inside the step method, instead of getting a strongly-typed
parameter the way `{int}` already works.

This is the least urgent of the three "missing feature" cards from this discussion - raw regex
is always an escape hatch, so nothing is actually blocked, just less convenient than it could be.

## Progress

**2026-11-17:** **Done**, PR [#13](https://github.com/HamerSoft/Pickle/pull/13) on branch
`feat/support-registering-custom-cucumber-expression-parameter-types`. A consumer can register
`[ParameterType("color", @"red|green|blue")]` on a static converter method (discovered by
assembly scanning, same as `[Given]`), or call `ParameterTypes.Register<T>(name, pattern,
converter)` directly - both feed one shared, process-wide registry inside
`StepPatternCompiler`. `ArgumentExtractor` now uses the registered converter's actual return
value, falling back to today's `Convert.ChangeType` only for the four built-ins and raw-regex
captures (which is unchanged).

**Checked directly while implementing - the gap was bigger than "no registration API":** the
vendored Cucumber Expressions library's `IParameterType` carries no converter/transform
function at all; `ArgumentExtractor.Convert` always did a blind `Convert.ChangeType` regardless
of the matched parameter type's name. Registering `{color}` with a perfect regex would still
have thrown at runtime without also wiring a converter lookup into `ArgumentExtractor` - which
this card's implementation added.

Design doc: `docs/superpowers/specs/2026-11-17-custom-parameter-types-design.md`. Plan:
`docs/superpowers/plans/2026-11-17-custom-parameter-types.md`. ADR:
`docs/adr/0015-custom-parameter-types.md`.

Verified on both runtimes per ADR 0001: Mono (`2022.3.16f1`, 227 EditMode + 6 PlayMode) and
CoreCLR (`7000.0.0a12`, 230 EditMode + 4 PlayMode), all green.

## Open Questions

- ~~What should the public registration API look like - a static method
  (`ParameterTypes.Register("color", pattern, converter)`), an attribute on a static
  method/class (consistent with how step/hook discovery already works via attributes), or
  both?~~ Both - one shared registry, two registration paths.
- ~~Does registration need to happen per-assembly (scanned the same way `StepRegistry`/
  `HookRegistry` scan for `[Given]`/`[BeforeScenario]`), or is a simple static registry call
  (e.g. from a `[InitializeOnLoadMethod]` in the consumer's own code) good enough?~~ Neither,
  exactly - one process-wide registry, additive only (no per-assembly scoping); the attribute
  path is discovered by scanning, the direct-call path is a plain static method, and both feed
  the same `Register`.
- ~~Should built-in types be overridable (a consumer redefining `{int}`), or only new names
  allowed, to avoid silently changing behavior for every existing step using a built-in
  type?~~ New names only - registering a built-in name is a loud, named error.
