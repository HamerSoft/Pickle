---
title: Leave unmatched Scenario Outline placeholders as literal text
reporter: Ruben Hamers
priority: medium
links:
    - type: relates-to
      card: substitute-scenario-outline-placeholders-into-tables-and-doc-strings
---

## Behaviour

**Checked directly against the current code:** `ScenarioStepListBuilder.Substitute` throws
`PickleOutlinePlaceholderException` when a `<token>` in a step doesn't match any Examples column,
and ADR 0007 means that turns the *entire* outline into one failing test. Upstream Cucumber
behaviour (and the Gherkin spec's own wording) is to leave an unmatched `<token>` as literal text
instead of erroring.

This matters because `<...>` is also valid, unrelated syntax inside a step - generic type names,
HTML-like snippets, or other angle-bracket text a step legitimately needs to contain. Today, any
such step breaks every example row of its outline, even though nothing is actually wrong with the
scenario.

Found while comparing Pickle against the Gherkin spec and Cucumber/Reqnroll (gap analysis,
2026-11-24).

## Open Questions

- Is there a case where today's "fail loud" behaviour is actually preferable (e.g. catching a
  genuine typo in a column name), and if so, should this become a warning in the report rather
  than silent pass-through?
- Does this interact with `substitute-scenario-outline-placeholders-into-tables-and-doc-strings` -
  i.e. should the "leave as literal" rule also apply when a table cell or doc string contains an
  unmatched placeholder?
