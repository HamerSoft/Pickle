# 0032. Feature-less feature files are valid input, not a parse error

**Status:** Accepted
**Date:** 2026-11-26

## Context

The Gherkin specification permits a `.feature` file with no `Feature:` block at all - e.g. one
that is empty, whitespace-only, or contains only comments. Verified directly against the
vendored parser (`Plugins/Gherkin.dll`, 33.1.0): parsing such a file succeeds, with
`GherkinDocument.Feature == null`.

`GherkinDocumentLoader.Load` did not account for this. It called `MapFeature(document.Feature)`
unconditionally, which threw a `NullReferenceException` on a null `Feature`. That exception
happened to be caught by `Load`'s own catch-all and rewrapped as a `PickleParseException`, so the
file never crashed the whole test suite - but the resulting failing test carried the NRE's own
unhelpful message ("Object reference not set to an instance of an object"), not a meaningful
description of what happened, for input that was never actually invalid.

## Decision

A `.feature` file whose parsed `GherkinDocument.Feature` is `null` maps to an empty
`PickleFeature` (no name, no Background, no Scenarios, no tags) - the same shape a `Feature:`
block with zero `Scenario:`s already produces. This is handled directly in `Load`, with no new
control-flow path needed in `GherkinSuiteAttribute.BuildFrom`: the existing "empty suite" case
already builds a `TestSuite` with zero tests for a feature with no scenarios.

This is deliberately not routed through ADR 0007's "one failing placeholder test" treatment.
That treatment is for a genuine author error (a file that fails to parse, or - before ADR 0019 -
an outline referencing a missing column). An empty, whitespace-only, or comments-only file is not
an error; it is often a deliberate stub or scaffolding file, and the Gherkin spec and every other
Cucumber implementation accept it without complaint.

## Consequences

- A feature-less file silently contributes zero tests. It neither fails the build nor shows up as
  a failing placeholder test.
- A feature-less file sitting alongside other, valid `.feature` files in the same test assembly
  does not prevent those other files' suites from building normally.
- `GherkinDocumentLoader.Load`'s signature and its callers are unchanged.

## References

- `docs/superpowers/plans/2026-11-26-group-6-parsing-model-robustness.md` and its design doc
  (`docs/superpowers/specs/2026-11-26-group-6-parsing-model-robustness-design.md`)
- `Editor/Parsing/GherkinDocumentLoader.cs` (`Load`)
- `docs/adr/0007-isolate-bad-features-to-one-failing-test.md` (why this is deliberately *not*
  routed through that treatment - this is valid input, not an author error)
