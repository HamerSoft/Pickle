# 0019. Leave unmatched Scenario Outline placeholders as literal text

**Status:** Partially superseded by [0034](0034-exclude-rule-level-background-from-outline-substitution.md) (the Rule-level Background clause only; everything else is unchanged and still Accepted)
**Date:** 2026-11-24

## Context

A Scenario Outline's `<column>` placeholders are substituted from its Examples table. A gap
analysis against Cucumber/Reqnroll (2026-11-24) found three problems with how Pickle did this:

- Substitution only reached step text. Data table cells, doc strings, and the outline's own
  scenario title were left with raw `<column>` text, even though the Examples row had a value
  for them.
- Substitution was applied to Feature-level Background steps, which run once per scenario and
  have no Examples row to draw from, so a placeholder there was substituted using the outline
  row's value even though Background steps should never be substituted at all.
- An unmatched placeholder - `<column>` with no matching Examples column - was a hard error,
  raised as `PickleOutlinePlaceholderException` and reported as one failing placeholder test
  (ADR 0007). The Gherkin specification and every other Cucumber implementation instead leave
  an unmatched placeholder as literal text.

ADR 0007 decided that a missing outline column becomes one failing test rather than throwing out
of `IFixtureBuilder.BuildFrom`. That decision was about containing the failure, and it is still
right for a feature file that fails to parse. It was the wrong answer for an unmatched
placeholder, because it made Pickle reject outlines that the Gherkin spec accepts.

## Decision

- **Full substitution reach.** Substitution now applies to step text, data table cells, doc
  strings, and the outline's own title. All four go through one shared helper, so they cannot
  drift apart.
- **Feature-level Background is excluded.** Feature-level Background steps are never substituted,
  because they run once per scenario and have no Examples row to draw from.
- **An unmatched placeholder is literal text.** A `<column>` with no matching Examples column is
  left exactly as written. It is never an exception. `PickleOutlinePlaceholderException` and its
  catch block are removed.

This partially supersedes ADR 0007. Only its "missing outline column becomes one failing test"
clause is superseded. Its parse-failure isolation decision is unchanged and remains Accepted.

## Consequences

- An outline with a typo'd column name no longer fails at build time with a dedicated message.
  It builds normally, and the literal `<column>` text reaches the step. If no step definition
  matches that text, the scenario fails at invocation time as an ordinary undefined-step failure,
  the same as upstream Cucumber. The cost is that the failure message points at the undefined
  step rather than naming the missing column.
- Substitution behaves the same across step text, tables, doc strings, and titles, so an author
  can rely on a placeholder meaning the same thing wherever it appears in an outline.
- Rule-level Background steps are **not** covered by this change. ADR 0006 flattens a Rule's
  Background into each scenario's steps at parse time, so by the time substitution runs those
  steps cannot be told apart from the scenario's own steps. Excluding them would need a new
  boundary/count field on `PickleScenario` marking where the flattened Background ends - the
  flattening itself stays as-is - and is tracked as a separate follow-up card.

## References

- `docs/superpowers/specs/2026-11-24-scenario-outline-placeholder-substitution-design.md`
- `docs/adr/0007-isolate-bad-features-to-one-failing-test.md` (partially superseded by this ADR)
- `docs/adr/0006-flatten-the-document-model.md` (why Rule-level Background is not covered)
- `Editor/Execution/ScenarioStepListBuilder.cs` (the shared substitution helper and the
  Background exclusion)
