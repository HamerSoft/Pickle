---
title: Support retrying a flaky scenario on failure
reporter: Ruben Hamers
priority: low
links:
    - type: relates-to
      card: tag-scoped-hooks
---

## Behaviour

**Checked directly against the current code:** there is no scenario-level retry-on-failure mechanism
anywhere in Pickle today. The built-in `Eventually` step (`EventuallySteps.Eventually`,
`Editor/Execution/BuiltInSteps/EventuallySteps.cs`) retries one *inner step*, once per frame, until it
stops throwing or a timeout elapses - but that's a per-step polling primitive a scenario author opts
into explicitly inside a single step's text (`Then eventually <step> within <n> seconds`), not an
automatic "if the whole scenario fails, re-run it N times" mechanism. A scenario that fails for a
different reason each time (e.g. intermittent physics/animation timing) has no retry path today short of
re-running the whole test suite.

Cucumber-JS's `--retry`/`retryTagFilter` CLI options retry a failed scenario a configured number of
times, optionally limited to scenarios carrying a specific tag (e.g. `@flaky`). Reqnroll has partial
support for this through the underlying test runner (NUnit/xUnit/MSTest)'s own retry facilities.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-17) - not ranked as crucial
by the "blocks real usage" bar (a CI-level re-run job is a workaround), but flagged as unusually relevant
to Unity specifically: PlayMode scenarios with frame-timing, physics, or animation assertions are a
plausible, recurring source of exactly the kind of flakiness this feature targets.

## Open Questions

- Pickle generates real NUnit `TestMethod` objects dynamically via `IFixtureBuilder`
  (`GherkinSuiteAttribute.BuildScenarioTest`, see ADR 0003) - can NUnit's own `[Retry(n)]` attribute
  (`NUnit.Framework.RetryAttribute`) simply be applied to those dynamically-built `TestMethod`s (e.g. via
  `NUnitTestCaseBuilder` the same way `ExpectedResult`/`HasExpectedResult` are already set and cleared in
  `BuildScenarioTest`), or does NUnit's retry mechanism assume a statically-declared attribute and not
  work on a dynamically-constructed test? This needs checking against NUnit's actual implementation
  before assuming either answer.
- If NUnit's own retry doesn't apply cleanly: does Pickle need its own retry loop around
  `ScenarioRunner.Run` (re-running `[BeforeScenario]`/`[AfterScenario]` hooks too, on every attempt, not
  just the steps), and if so, does a hook that has side effects (e.g. seeding test data) need to be aware
  it might run more than once for "the same" scenario?
- Should retry be opt-in per scenario via a tag (`@retry` or `@flaky`, mirroring Cucumber-JS's
  `retryTagFilter`), a global default retry count, or both - and does the retry count need to be
  configurable per-tag (e.g. `@retry(3)`) or is a single global count/tag-presence check enough for a
  first cut?
- Reporting: does a scenario that fails once but passes on retry show up in `pickle-report.txt`
  (`Editor/Reporting`) as a plain pass, a "passed after N retries" note, or does every attempt's result
  get recorded?

## Decision

Declined, 2026-11-24: a mechanism to "support" flaky scenarios would mask real failures instead of
fixing them, and would promote flaky-test accumulation rather than discourage it - a scenario that
fails once is a failure. A CI-level re-run job remains the workaround if flakiness becomes a real
problem.
