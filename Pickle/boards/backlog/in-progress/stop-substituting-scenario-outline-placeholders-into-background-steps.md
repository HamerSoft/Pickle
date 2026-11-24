---
title: Stop substituting Scenario Outline placeholders into Background steps
reporter: Ruben Hamers
priority: medium
links:
    - type: relates-to
      card: substitute-scenario-outline-placeholders-into-tables-and-doc-strings
---

## Behaviour

**Checked directly against the current code:** `ScenarioStepListBuilder.Build` joins the Feature's
(and Rule's) Background steps onto the scenario's own steps *before* `Substitute` runs, so a
Background step containing `<col>` text gets placeholder substitution applied to it. Upstream
Cucumber does not substitute outline placeholders into Background steps at all - Background steps
run identically for every example row, independent of which outline is below them.

In practice this means a Background step that happens to contain an unrelated `<...>` token can
be accidentally "fixed" by whatever Examples columns the following outline defines, or - combined
with `leave-unmatched-scenario-outline-placeholders-as-literal-text` - can fail outlines it has no
business being coupled to.

Found while comparing Pickle against the Gherkin spec and Cucumber/Reqnroll (gap analysis,
2026-11-24).

## Open Questions

- Does fixing this require tagging each step with "came from Background" before the join, so
  `Substitute` can skip those, or restructuring `Build` to substitute the outline's own steps
  first and append Background steps afterward?
