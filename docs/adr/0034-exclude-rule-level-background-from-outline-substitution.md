# 0034. Exclude Rule-level Background steps from Scenario Outline placeholder substitution

**Status:** Partially supersedes [0019](0019-leave-unmatched-scenario-outline-placeholders-literal.md) (only its "Rule-level Background steps are not covered" consequence; everything else in 0019 is unchanged and still Accepted)
**Date:** 2026-11-26

## Context

ADR 0019 excluded Feature-level Background steps from Scenario Outline placeholder substitution,
but explicitly left Rule-level Background steps uncovered: ADR 0006 flattens a Rule's own
Background into its scenarios' `Steps` at parse time (`GherkinDocumentLoader.MapScenario`), so by
the time `ScenarioStepListBuilder.Build` runs, those steps are already indistinguishable from the
scenario's own. `Build` only skipped substitution for the first `feature.Background.Count`
entries of the combined step list, so a Rule's Background steps - falling on the "scenario" side
of that line - still had `<column>` placeholders substituted from whatever outline followed,
even though they run once per scenario with no Examples row to draw from.

## Decision

`PickleScenario` gains a `RuleBackgroundStepCount` property (default `0`, set only when mapping a
scenario nested in a `Rule`, to the count of that Rule's own Background steps).
`ScenarioStepListBuilder.Build`'s skip count widens from `feature.Background.Count` to
`feature.Background.Count + scenario.RuleBackgroundStepCount`, so both layers are excluded
together.

This uses the same "index split via a plain count" shape ADR 0019 already chose for the
Feature-level case, rather than a per-step `IsBackground` flag - it does not add Rule-aware
branching anywhere outside parsing, consistent with ADR 0006's stated goal; it adds one integer
that marks where a scenario's already-flattened leading steps end.

## Consequences

- A Rule's own Background steps are now excluded from Scenario Outline placeholder substitution,
  matching the existing Feature-level exclusion and matching upstream Cucumber (which never
  substitutes into Background steps at either level).
- A scenario with both a Feature-level and a Rule-level Background excludes both, since the two
  counts simply add.
- `PickleScenario`'s existing constructor call sites keep compiling unchanged (the new parameter
  defaults to `0`).

## References

- `docs/superpowers/plans/2026-11-26-group-6-parsing-model-robustness.md` and its design doc
  (`docs/superpowers/specs/2026-11-26-group-6-parsing-model-robustness-design.md`)
- `docs/adr/0006-flatten-the-document-model.md` (why Rule-level Background is already
  indistinguishable from the scenario's own steps by the time this runs)
- `docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md` (the Feature-level
  precedent this extends, and the consequence this partially supersedes)
- `Editor/Parsing/PickleDocumentModel.cs` (`PickleScenario.RuleBackgroundStepCount`)
- `Editor/Execution/ScenarioStepListBuilder.cs` (`Build`'s skip count)
