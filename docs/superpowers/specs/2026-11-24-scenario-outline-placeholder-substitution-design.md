---
title: Scenario Outline placeholder substitution - full reach, Background exclusion, literal pass-through
date: 2026-11-24
reporter: Ruben Hamers
status: design
---

# Scenario Outline placeholder substitution - full reach, Background exclusion, literal pass-through

## Intent and why

From the Gherkin/Cucumber/Reqnroll gap analysis (2026-11-24), four bugs in
`ScenarioStepListBuilder`'s outline placeholder handling, bundled as "Group 1" because they all
touch the same `Substitute`/`BuildName`/`Build` method family and share test fixtures:

- `substitute-scenario-outline-placeholders-into-tables-and-doc-strings` - `Substitute` only
  replaces `<col>` in `step.Text`; `step.Table` and `step.DocString` pass through unchanged, so a
  table-driven or doc-string-driven outline silently runs with the literal `<col>` text instead of
  the row's value.
- `substitute-scenario-outline-placeholders-into-the-scenario-name` - `BuildName` never replaces
  `<col>` in the outline's own title; the Test Runner shows the literal text.
- `stop-substituting-scenario-outline-placeholders-into-background-steps` - `Build` joins
  `feature.Background` onto `scenario.Steps` *before* `Substitute` runs, so a Background step
  containing `<col>` gets substitution applied to it, even though Background steps run once per
  scenario, independent of which outline row follows.
- `leave-unmatched-scenario-outline-placeholders-as-literal-text` - an unmatched `<token>` throws
  `PickleOutlinePlaceholderException`, failing the whole outline (ADR 0007), instead of being left
  as literal text the way the Gherkin spec's reference `pickles` compiler and every other Cucumber
  implementation handle it.

## Goals

- `<col>` is substituted into step text (unchanged), every `PickleDataTable` cell, and
  `PickleStep.DocString` content.
- `<col>` is substituted into the outline's own scenario title (`BuildName`'s `title` parameter).
- A **Feature-level** Background step is never substituted, regardless of what any outline below
  it in the same feature defines.
- An unmatched `<token>` (no matching Examples column) is left as the literal text `<token>`,
  not an error - this applies everywhere substitution happens (step text, table cells, doc
  string, scenario title).

## Non-goals

- **Rule-level Background steps remain subject to substitution.** ADR 0006 flattens a `Rule`'s
  own Background into `scenario.Steps` during parsing (`GherkinDocumentLoader.MapScenario`) -
  by the time `ScenarioStepListBuilder.Build` runs, those steps are already indistinguishable
  from the scenario's own. Excluding them too would mean giving `PickleScenario` a new field
  just to mark that boundary, which cuts against ADR 0006's explicit goal of keeping
  Rule-awareness out of everything downstream of parsing. Tracked separately as a new backlog
  card (see "Follow-up card" below), not fixed by this change.
- **Doc string media type.** Preserving `"""json`'s media type is `preserve-doc-string-media-type`,
  a separate, unrelated model change (`PickleStep.DocString` stays a plain `string` here).
- No change to how a step whose text still contains a literal, un-bound `<token>` is reported -
  it fails exactly like any other undefined step (`StepRegistry.Match` finds no binding), with no
  special-cased message about placeholders.

## Approaches considered

1. **One shared substitution routine, reused everywhere.** `Substitute`'s per-step text logic
   becomes a small `Replace(text, row)` helper; step text, every table cell, the doc string, and
   the scenario title all call the same helper. Chosen - the alternative (three or four separate
   near-identical `Regex.Replace` call sites) would need the unmatched-placeholder behavior fixed
   in multiple places instead of one.
2. **Unmatched placeholder → literal, via the same helper.** Rather than keeping
   `PickleOutlinePlaceholderException` and catching it to produce the "leave literal" behavior,
   `Replace` itself returns the matched text unchanged when the row has no such column. This
   makes `PickleOutlinePlaceholderException` dead - nothing in the codebase throws it anymore
   (confirmed: the only throw site is the one being removed). Per this project's own
   no-dead-code convention, and the user's explicit choice, the exception type, its
   `GherkinSuiteAttribute` catch block, and the `OUTLINE_ERROR_SUFFIX` constant are deleted
   outright rather than kept unused "just in case."
3. **Background exclusion: skip substitution by position, not by a new per-step flag.** `Build`
   already computes `feature.Background.Concat(scenario.Steps).ToList()` and runs
   `ResolveKeywords` over the combined list *before* any outline expansion - that combined pass
   has to keep seeing both halves together, because keyword resolution (`And`/`But` → nearest
   concrete `Given`/`When`/`Then`) can span the Background/scenario boundary (see
   `Build_ResolvesAScenarioSStepAcrossTheBackgroundBoundary`, which must keep passing unchanged).
   What changes is only the per-row substitution step: instead of calling `Substitute` on every
   entry of the resolved list, the first `feature.Background.Count` entries are passed through
   unchanged and only the remaining (scenario-originated) entries are substituted. Chosen over
   threading a new boolean per `PickleStep` - no model change, just an index split at the one
   call site that already knows both counts.
4. **Rule-level Background: deferred, not silently dropped.** Considered widening
   `PickleScenario` with a `RuleBackgroundStepCount` (or similar) now, to fix both levels in one
   pass. Rejected for this change per explicit decision: the Feature-level fix is the clean,
   separable case; Rule-level needs new public-model surface and its own design discussion,
   weighed against ADR 0006's stated goal, so it becomes its own card instead of being bundled in
   here.

## Decisions

### Shared `Replace` helper (supersedes the inline logic in `Substitute`)

```csharp
private static string Replace(string text, IReadOnlyDictionary<string, string> row) =>
    PlaceholderPattern.Replace(text, match =>
        row.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
```

`match.Value` is the whole matched `<token>` text (including the angle brackets), so an unmatched
placeholder is returned exactly as written. This one change is what makes
`leave-unmatched-scenario-outline-placeholders-as-literal-text` true everywhere `Replace` is used,
without a separate "throw vs. don't" branch per call site.

### `Substitute` reaches the table and doc string

```csharp
private static PickleStep Substitute(PickleStep step, IReadOnlyDictionary<string, string> row)
{
    var text = Replace(step.Text, row);
    var table = step.Table == null ? null : new PickleDataTable(
        step.Table.Rows.Select(r => (IReadOnlyList<string>)r.Select(cell => Replace(cell, row)).ToList()).ToList());
    var docString = step.DocString == null ? null : Replace(step.DocString, row);
    return new PickleStep(step.Keyword, text, table, docString);
}
```

### `BuildName` substitutes the title

`Build`'s call site changes from `BuildName(scenario.Name, scenario.Examples.Columns, row)` to
`BuildName(Replace(scenario.Name, row), scenario.Examples.Columns, row)`. `BuildName` itself is
unchanged - it already just takes a `title` string and appends the `"(col: val, ...)"` suffix.

### Background exclusion, Feature-level only

In `Build`, the per-row case construction changes from:

```csharp
var rowSteps = steps.Select(step => Substitute(step, row)).ToList();
```

to skipping substitution for the leading `feature.Background.Count` entries of `steps` (the same
list `ResolveKeywords` already returned, keyword resolution unchanged):

```csharp
var backgroundCount = feature.Background.Count;
var rowSteps = steps.Select((step, index) => index < backgroundCount ? step : Substitute(step, row)).ToList();
```

### Unmatched placeholder: deletions

- `PickleOutlinePlaceholderException` class (`ScenarioStepListBuilder.cs`) - deleted.
- `GherkinSuiteAttribute`'s `catch (PickleOutlinePlaceholderException e)` block and the
  `OUTLINE_ERROR_SUFFIX` constant - deleted. The `catch (PickleParseException e)` block (feature
  file parse failures) is untouched - ADR 0007's parse-failure isolation strategy still applies,
  only its outline-placeholder clause goes away.
- Three existing tests pinned to the old throw-based behavior are replaced (see the plan for the
  exact new test names/assertions):
  - `ScenarioStepListBuilderTests.Build_ThrowsPickleOutlinePlaceholderException_WhenRowMissingAReferencedColumn`
  - `GherkinSuiteAttributeTests.BuildFrom_OutlineExpansionFailure_StillTagsTheFallbackTestWithFeatureAndScenarioTags`
  - `GherkinSuiteAttributeTests.BuildFrom_AnOutlineWithAMissingColumn_BecomesOneFailingTest_WithoutBreakingOtherFeatures`

### ADR

New `docs/adr/0019-leave-unmatched-scenario-outline-placeholders-literal.md` records this whole
combined decision (full substitution reach, Feature-level Background exclusion, and literal
pass-through for an unmatched placeholder), explicitly superseding the "missing outline column
becomes one failing test" clause of `docs/adr/0007-isolate-bad-features-to-one-failing-test.md`.
ADR 0007's own Status line is updated to note the partial supersession; its parse-failure
isolation decision (the other half of that ADR) is unchanged and stays Accepted.

### Follow-up card

A new backlog card is opened (not implemented here): Rule-level Background steps still receive
Outline placeholder substitution, because ADR 0006's parse-time flattening makes them
indistinguishable from the scenario's own steps by the time `ScenarioStepListBuilder` runs. `low`
priority, `relates-to` this group's hub card.

## What's left to the builder

- Exact prose of ADR 0019 and the one-line amendment to ADR 0007's Status.
- Exact new test method names for the three replaced `GherkinSuiteAttributeTests`/
  `ScenarioStepListBuilderTests` cases (the plan names them; minor wording is the builder's call).
