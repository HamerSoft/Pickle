# 0002. Vendor official upstream libraries and use their full capability

**Status:** Accepted
**Date:** 2026-11-05 (reinforced 2026-11-17)

## Context

Pickle's core job - parsing Gherkin and compiling Cucumber Expressions - is already solved by
Cucumber's own open-source tooling. Writing a Gherkin grammar or an expression compiler from
scratch would duplicate well-tested upstream work and diverge from the ecosystem's own
behavior over time.

A concrete test of this principle came up while building a step-definition-snippet generator
for missing steps: the obvious approach was a hand-rolled heuristic (detect numbers, detect
quoted strings, guess placeholder types). Disassembling the already-vendored
`CucumberExpressions.dll` (via `monodis`, since this capability isn't part of its public,
documented surface Pickle had used so far) turned up `CucumberExpressionGenerator` - the exact
official snippet generator Cucumber-JVM/behave use, already shipped in the DLL, simply unused
until then.

## Decision

Pickle vendors the official Cucumber Gherkin parser (`Plugins/Gherkin.dll`) and the official
Cucumber Expressions library (`Plugins/CucumberExpressions.dll`) rather than reimplementing
either. When a new feature needs parsing/matching/generation behavior, the vendored library's
own capability is checked first - including via disassembly when its use isn't already
established in the codebase - before writing new logic. Only the glue Pickle genuinely owns
(e.g. its own `IParameterTypeRegistry`, since the vendored library ships no default one) gets
hand-written.

## Consequences

- New features can cost less than expected once the vendored library's real surface is known -
  the snippet generator needed no custom detection algorithm at all.
- Vendored behavior isn't always fully knowable from its public API alone; a one-off disassembly
  pass (or a throwaway probe program compiled against the real DLL) is sometimes the only way
  to find out what it actually does for a given input before committing to using it.
- A vendored type's defaults can be wrong for Pickle's purposes without being wrong in general -
  `{word}`'s `UseForSnippets` defaulting to `true` was correct for matching but produced
  near-garbage snippets; the fix was a Pickle-side registry choice, not a library bug.

## References

- `docs/ARCHITECTURE.md` - Parsing layer description, "Pickle vendors the official Cucumber
  Gherkin parser... rather than hand-rolling grammar."
- `docs/superpowers/specs/2026-11-17-missing-step-snippet-design.md` - the `CucumberExpressionGenerator`
  discovery and the `{word}`/`UseForSnippets` fix.
- `Editor/Parsing/StepPatternCompiler.cs`, `Editor/Discovery/MissingStepSnippetGenerator.cs`.
