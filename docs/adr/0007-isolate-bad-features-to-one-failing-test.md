# 0007. Isolate a bad feature file/outline to one failing test

**Status:** Partially superseded by [0019](0019-leave-unmatched-scenario-outline-placeholders-literal.md) (the outline-placeholder clause only; the parse-failure isolation decision is unchanged and still Accepted)
**Date:** 2026-11-05

## Context

A `.feature` file that fails to parse, or a Scenario Outline step referencing an `<column>`
placeholder with no matching Examples column, is a real author error. It could be allowed to
throw out of `IFixtureBuilder.BuildFrom` (NUnit's test-tree-build step), or be contained.

## Decision

Both failure modes become one failing placeholder test instead of throwing out of `BuildFrom`.
A parse failure is reported as `PickleParseException`; a missing outline column as
`PickleOutlinePlaceholderException` - both scoped to the one scenario/file affected.

## Consequences

- One broken feature file never takes down every other feature file's tests in the same test
  assembly - the rest of the suite still builds and runs normally.
- The author sees a clearly-named failing test pointing at the actual problem, in the same
  place every other test failure shows up, rather than a cryptic exception stopping test
  discovery for the whole assembly.

## References

- `docs/ARCHITECTURE.md` - "One failing placeholder test beats one crashed suite."
- `Editor/Execution/GherkinSuiteAttribute.cs`, `Editor/Execution/ScenarioStepListBuilder.cs`
  (`PickleOutlinePlaceholderException`), `Editor/Parsing/GherkinDocumentLoader.cs`
  (`PickleParseException`).
