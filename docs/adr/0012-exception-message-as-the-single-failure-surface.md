# 0012. Thread failure detail through `Exception.Message` once, not per reporting surface

**Status:** Accepted
**Date:** 2026-11-15 (generalized 2026-11-17)

## Context

A step failure's detail needs to reach two places that read it independently: the live Unity
Test Runner window (via the exception NUnit reports) and `pickle-report.txt`
(`PickleStepResult.Message`, written by `PrettyReportWriter`). Both already read whatever is
in `Exception.Message` at the point the failure is recorded. Two concrete cases needed to add
detail to a failure beyond its original, generic text: `PickleDisabledStepException` naming
the disabled method and its reason, and (later) a generated step-definition snippet for a
missing step.

## Decision

Build the richer detail into the **same exception instance** that's already going to be
rethrown and recorded, via its `Message`, rather than inventing a second channel per
consumer. `PickleDisabledStepException` builds its full message in its constructor.
`PickleMissingStepException` goes further, since its detail (a generated snippet) isn't known
at construction time: it exposes a mutable `Snippet` property and overrides `Message`
(`virtual` on `Exception`) to append it when set, letting a catch site far from the original
`throw` decorate the exception after the fact, with the single `Message` override still the
only place that formats the combined text.

## Consequences

- Adding detail to a failure costs no new plumbing to whichever surfaces already consume
  `Exception.Message` - the Test Runner window and the pretty-text report both pick it up for
  free, automatically, with nothing added at either consumer.
- The decorating call site must mutate the *same* exception instance that gets rethrown
  (e.g. via `ExceptionDispatchInfo.Capture(failure).Throw()`), not construct a new one, or the
  decoration is invisible to whichever consumer reads the rethrown object directly.
- A catch site that decorates must know which pairing (keyword/text, method/reason) is
  actually correct for the text it's reacting to - e.g. `EventuallySteps` decorates with its
  own inner step's text/hardcoded `"Then"` keyword, never the outer `"eventually ... within ...
  seconds"` step's, which would be a wrong, misleading message.

## References

- Done card: `guard-against-shared-registry-leaking-test-only-fixtures.md` (`PickleDisabledStepException`).
- `docs/superpowers/specs/2026-11-17-missing-step-snippet-design.md` - `Snippet`/`Message` decision.
- `Editor/Discovery/StepRegistry.cs`, `Editor/Execution/ScenarioRunner.cs`,
  `Editor/Execution/BuiltInSteps/EventuallySteps.cs`.
