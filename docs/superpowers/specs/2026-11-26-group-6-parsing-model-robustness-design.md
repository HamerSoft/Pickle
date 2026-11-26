---
title: 'Group 6: parsing-model robustness - feature-less files, doc string media type, Rule-level Background exclusion'
date: 2026-11-26
reporter: Ruben Hamers
status: design
---

# Group 6: parsing-model robustness

## Intent and why

From the Gherkin/Cucumber/Reqnroll gap analysis (2026-11-24), three remaining parsing-model gaps,
bundled as "Group 6" even though they touch different parts of the parsing/execution pipeline -
each is a loose end left on the board after Groups 1-5:

- `handle-feature-less-feature-files-gracefully`
- `preserve-doc-string-media-type`
- `exclude-rule-level-background-steps-from-outline-placeholder-substitution` - the Rule-level
  follow-up Group 1 explicitly deferred (ADR 0019's "not covered" consequence).

## Goals

- A `.feature` file with no `Feature:` block (empty, whitespace-only, or comments-only) parses
  cleanly and contributes zero tests - no crash, no misleading error message.
- A step's doc string media type (e.g. the `json` in ` ```json `) is preserved end-to-end and
  available to a step definition that wants it, without breaking any existing step signature that
  takes a trailing `string` doc string.
- A Rule's own Background steps are excluded from Scenario Outline placeholder substitution,
  matching how a Feature-level Background is already excluded (ADR 0019) and matching upstream
  Cucumber.

## Non-goals

- No change to how an actually malformed feature file (e.g. a bare `Scenario:` with no `Feature:`
  line) is reported - already a correct `PickleParseException`, isolated to one failing test per
  ADR 0007.
- No change to `PickleStep.DocString`'s type or any existing call site that reads it as a plain
  string - the media type is additive.
- No change to Feature-level Background exclusion (ADR 0019) - already correct.

## Approaches considered

### 1. Feature-less files

Verified directly against the vendored parser (`Plugins/Gherkin.dll`, 33.1.0): an empty,
whitespace-only, or comments-only `.feature` file parses successfully with
`GherkinDocument.Feature == null`. A bare `Scenario:` with no `Feature:` line is a genuine
`CompositeParserException` (already correctly surfaced as a `PickleParseException`). Today,
`GherkinDocumentLoader.MapFeature(document.Feature)` throws a `NullReferenceException` on the
null case, which `Load`'s catch-all happens to convert into a `PickleParseException` carrying the
NRE's own unhelpful message - not a suite crash, but a misleading one.

- **Chosen:** treat `Feature == null` as legal, empty input. `Load` returns an empty
  `PickleFeature` (no name, no Background, no Scenarios, no tags) for it - the same shape a
  `Feature:` block with zero `Scenario:`s already produces today (verified: `BuildFeatureSuite`
  already builds a suite with zero tests and no error for that case). No new control-flow path in
  `GherkinSuiteAttribute` is needed - the existing "empty suite" case does the work.
- Rejected: a dedicated "no scenarios in this file" placeholder test, ADR 0007's treatment for a
  genuine author error. An empty/comments-only file is valid input, not an error - often a
  deliberate stub - and treating it as a failure would make Pickle noisier than upstream Cucumber
  for a case the Gherkin spec explicitly allows.

### 2. Doc string media type

Verified: `ArgumentExtractor.Extract` binds a step method's trailing `string` parameter straight
from `step.DocString` (`Editor/Discovery/ArgumentExtractor.cs:69-77`). Changing
`PickleStep.DocString`'s type to a wrapper would break every existing step signature of that
shape. Also verified against the vendored parser: a doc string's `ContentType` field (the Gherkin
AST's name for the media type) is `null` when no media type is written, and the literal tag
(e.g. `"json"`) otherwise - no extra null-handling needed, it flows straight through.

- **Chosen:** keep `PickleStep.DocString` as a plain string, untouched. Add
  `PickleStep.DocStringMediaType` (nullable string, mapped from `DocString.ContentType`). Add a
  new `PickleDocString` type (`Content`, `MediaType`) that `ArgumentExtractor` recognizes as an
  alternative trailing-parameter type, alongside the existing `string` and `PickleDataTable`
  cases - the same additive pattern ADR 0018/0022 used for typed table binding alongside the raw
  table. A step that wants the media type declares a trailing `PickleDocString` parameter instead
  of `string`; every existing step keeps working unchanged.
- Rejected: replacing `DocString`'s type outright - a breaking change for no reason, since the
  additive wrapper gets the same capability for free.

### 3. Rule-level Background exclusion

Verified the flow: `GherkinDocumentLoader.MapScenario` already prepends a Rule's own Background
steps into `scenario.Steps` (ADR 0006's flattening); `ScenarioStepListBuilder.Build` then only
skips substitution for the first `feature.Background.Count` entries of the combined list, so a
Rule's Background steps land on the "scenario" side of that line and get substituted - exactly
the gap ADR 0019 flagged and deferred.

- **Chosen:** give `PickleScenario` a `RuleBackgroundStepCount` (default `0`, set only when
  mapping a Rule's scenarios), and widen `Build`'s skip count from `feature.Background.Count` to
  `feature.Background.Count + scenario.RuleBackgroundStepCount`. Same "index split, no per-step
  flag" shape ADR 0019 already chose for the Feature-level case - a plain count, not Rule-aware
  branching, so it doesn't work against ADR 0006's stated goal.
- Rejected: a per-step `IsBackground` flag on `PickleStep` - threading a new field through every
  step for a boundary that's always a contiguous prefix is more state than one count.

## Decisions

### Feature-less files

`GherkinDocumentLoader.Load`:

```csharp
public static PickleFeature Load(string absoluteFilePath)
{
    try
    {
        var document = new Parser().Parse(absoluteFilePath);
        return document.Feature == null
            ? new PickleFeature(null, new List<PickleStep>(), new List<PickleScenario>())
            : MapFeature(document.Feature);
    }
    catch (Exception ex)
    {
        throw new PickleParseException(absoluteFilePath, ex.Message);
    }
}
```

`GherkinSuiteAttribute.FeatureDisplayName` already falls back to the file name when
`feature.Name` is null/blank, so the resulting (empty) suite is named after the file, same as any
other feature with no name.

### Doc string media type

`PickleStep` gains:

```csharp
public string DocStringMediaType { get; }
```

via a new, optional trailing constructor parameter (default `null`), so the existing ~15 call
sites keep compiling unchanged. `GherkinDocumentLoader.MapStep` reads
`docStringArgument.ContentType` alongside `.Content`. `ScenarioStepListBuilder`'s
`ResolveKeywords` and `Substitute` carry the media type through unchanged - it's never
substituted, since placeholders only ever appear in content.

New type in `PickleDocumentModel.cs`:

```csharp
public sealed class PickleDocString
{
    public string Content { get; }
    public string MediaType { get; }

    public PickleDocString(string content, string mediaType)
    {
        Content = content;
        MediaType = mediaType;
    }
}
```

`ArgumentExtractor.Extract`'s trailing-parameter check gains a branch: `last ==
typeof(PickleDocString)` -> `trailing = new PickleDocString(step.DocString,
step.DocStringMediaType)`, with the same "the method expects a doc string but the step has none"
guard the existing `string` branch already has.

### Rule-level Background exclusion

`PickleScenario` gains:

```csharp
public int RuleBackgroundStepCount { get; }
```

via a new constructor parameter defaulting to `0`. `GherkinDocumentLoader.MapScenario` passes
`ruleBackground.Count`. `ScenarioStepListBuilder.Build`'s one relevant line changes from:

```csharp
var backgroundCount = feature.Background.Count;
```

to:

```csharp
var backgroundCount = feature.Background.Count + scenario.RuleBackgroundStepCount;
```

## ADRs

Three new ADRs, numbered sequentially from 0032 (per `docs/adr/README.md`'s "never renumber,
supersede by amendment" rule):

- **0032** - Feature-less feature files are valid input, not a parse error.
- **0033** - Preserve and bind a doc string's media type, additively.
- **0034** - Exclude Rule-level Background steps from Scenario Outline placeholder substitution.
  Partially supersedes ADR 0019 (its "Rule-level Background steps are not covered" consequence);
  ADR 0019's Status line gets the same "Partially superseded by 0034" treatment ADR 0007 already
  has for 0019.

## What's left to the builder

- Exact prose of ADRs 0032-0034.
- Exact new test method names (the plan names the key ones; minor wording is the builder's call).
