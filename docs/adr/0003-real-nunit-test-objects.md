# 0003. Generate real NUnit test objects, not a custom runner

**Status:** Accepted
**Date:** 2026-11-05

## Context

A Gherkin-to-tests bridge could be built as its own standalone runner (parse features, run
them, produce its own pass/fail report, maybe a dedicated results window) or as a thin layer
that produces objects NUnit and Unity's Test Runner already understand natively.

## Decision

Pickle never writes its own test runner. `GherkinSuiteAttribute` implements NUnit's own
`IFixtureBuilder` extension point - the same one Unity's built-in test-generation attributes
use. Each Gherkin scenario becomes a real `TestMethod` built via NUnit's own
`NUnitTestCaseBuilder.BuildTestMethod`, wrapping one genuinely reflected method
(`PickleScenarioTestMethods.RunPickleScenario`) rather than a synthetic proxy.

## Consequences

- Scenarios are indistinguishable from hand-written tests to the Test Runner window, `dotnet
  test`-style CI result parsers, and NUnit itself - no separate results format to reconcile.
- The wrapping method must genuinely return `IEnumerator` by reflection, not just by
  declaration behind an attribute: Unity's `WorkItemFactory` decides whether to frame-pump a
  test purely by inspecting the real reflected return type. A synthetic wrapper would silently
  run as an instant `[Test]` instead of a frame-pumped `[UnityTest]`.
- Discovery happens at domain-reload/test-tree-build time, not at "Run" time - editing a
  `.feature` file and recompiling is what makes scenarios appear, disappear, or rename in the
  Test Runner tree, not clicking Run.

## References

- `docs/ARCHITECTURE.md` - "Real NUnit objects, not a custom runner."
- `docs/TEST_DISCOVERY.md` - full walkthrough of why the wrapping method must be real.
- `Editor/Execution/GherkinSuiteAttribute.cs`.
