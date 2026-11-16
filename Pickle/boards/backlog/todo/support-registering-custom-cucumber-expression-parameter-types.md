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

## Open Questions

- What should the public registration API look like - a static method
  (`ParameterTypes.Register("color", pattern, converter)`), an attribute on a static
  method/class (consistent with how step/hook discovery already works via attributes), or
  both?
- Does registration need to happen per-assembly (scanned the same way `StepRegistry`/
  `HookRegistry` scan for `[Given]`/`[BeforeScenario]`), or is a simple static registry call
  (e.g. from a `[InitializeOnLoadMethod]` in the consumer's own code) good enough?
- Should built-in types be overridable (a consumer redefining `{int}`), or only new names
  allowed, to avoid silently changing behavior for every existing step using a built-in type?
