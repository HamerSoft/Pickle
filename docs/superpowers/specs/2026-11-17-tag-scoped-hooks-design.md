---
title: Tag-scoped BeforeScenario/AfterScenario hooks
date: 2026-11-17
reporter: Ruben Hamers
status: design
---

# Tag-scoped BeforeScenario/AfterScenario hooks

## Intent and why

From `Pickle/boards/backlog/in-progress/tag-scoped-hooks.md`: `[BeforeScenario]`/
`[AfterScenario]` take no arguments today, so every hook method runs for *every*
scenario, unconditionally. Real suites commonly want a hook that only applies to
scenarios carrying a particular tag - e.g. "only spin up a browser/server before `@ui`
scenarios," or "only seed test data before `@needs-data` ones." Today that has to be
hand-rolled inside the hook body (reading `TestContext.CurrentContext.Test.Properties`
or similar), which works but isn't what reaching for `[BeforeScenario("ui")]`-style
tag scoping would lead anyone to expect.

The card flagged that this needs real plumbing: `ScenarioRunner.Run` never reads
scenario tags at all; `PickleScenarioCase.Tags` only holds an outline row's own
(Examples-block) tags, not the full feature+scenario+case union that
`GherkinSuiteAttribute.BuildFeatureSuite` already computes separately (and uses only
for NUnit's `Category` property); and `HookRegistry.RunBeforeScenario`/
`RunAfterScenario` take a `ScenarioContainer`, not a case or its tags, so they have no
way to filter even if they wanted to.

## Goals

- `[BeforeScenario("ui")]`/`[AfterScenario("ui")]` run only for a scenario tagged
  `@ui` - matched against the same tag set already surfaced through NUnit's
  `Category` (feature tags + scenario tags + the scenario's own Examples-row tags,
  union), not just the Examples-row subset `PickleScenarioCase.Tags` holds today.
- A hook can be scoped to more than one tag with OR semantics:
  `[BeforeScenario("ui", "smoke")]` runs for a scenario carrying either.
- An untagged `[BeforeScenario]`/`[AfterScenario]` (today's shape, no arguments)
  keeps running for every scenario, unconditionally - fully backward compatible with
  every hook already in the wild. Tag-scoping is opt-in.

## Non-goals

- No Cucumber-style tag expressions (`@a and @b`, `not @c`). OR-over-a-tag-list
  covers the motivating cases (`@ui`, `@needs-data`) without a parser/evaluator; AND/
  NOT can be layered on later as a separate attribute overload if a real need shows
  up, without breaking this shape.
- No change to how `BeforeScenario`/`AfterScenario` failures are collected, pumped,
  or reported - only which hooks get invoked changes.

## Approaches considered

1. **Pass the scenario's tags as a new parameter threaded all the way from
   `GherkinSuiteAttribute.BuildFeatureSuite`** (where the full union is computed
   today) through `PickleScenarioTestMethods.RunPickleScenario` into
   `ScenarioRunner.Run`. Works, but means carrying a second piece of per-case data
   alongside `PickleScenarioCase` through every layer, when the case object is
   already the thing that flows through all of them.
2. **Fold the full tag union into `PickleScenarioCase.Tags` itself, computed once in
   `ScenarioStepListBuilder.Build`** (which already has `feature` and `scenario` in
   scope) - chosen. `PickleScenarioCase.Tags` changes meaning from "this case's own
   Examples-row tags" to "every tag this case carries" (feature + scenario + its own
   Examples-row tags, stripped of `@`, deduped). `ScenarioRunner.Run` then simply
   reads `scenarioCase.Tags` - no new parameter threading required, since the case is
   already passed end to end. `GherkinSuiteAttribute.BuildFeatureSuite`'s own
   `feature.Tags.Concat(scenario.Tags)...` computation, used today for NUnit's
   `Category` property, becomes redundant for any scenario that built successfully -
   it can read `scenarioCase.Tags` directly, collapsing two computations of the same
   union into one. (The feature+scenario-only union is still computed and still
   needed for the one path that has no `PickleScenarioCase` to read from: a Scenario
   Outline that failed to expand, where the fallback failing test still needs its
   `Category` tags.)
3. **Store tags on `ScenarioContainer`, let `HookRegistry` resolve them from the
   container.** Rejected - turns a plain data dependency into a DI lookup for no
   benefit, and couples `HookRegistry`'s filtering to the container's resolution
   mechanics.

## Decisions

### Attribute shape

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeScenarioAttribute : Attribute
{
    public IReadOnlyList<string> Tags { get; }
    public BeforeScenarioAttribute(params string[] tags) { ... }
}
```

Same shape for `AfterScenarioAttribute`. A tag given with or without a leading `@`
(`"ui"` or `"@ui"`) is accepted - stripped the same way scenario/feature tags already
are, so a hook's tags and a scenario's tags are always compared on equal footing.
No tags given (`[BeforeScenario]`) means "no filter, always runs" - not "runs for
nothing."

### `PickleScenarioCase.Tags` becomes the full union

`ScenarioStepListBuilder.Build(feature, scenario)` computes
`feature.Tags.Concat(scenario.Tags).Select(StripTagPrefix).Distinct()` once per
scenario (mirroring what `GherkinSuiteAttribute` already does today) and folds it into
**every** `PickleScenarioCase` it builds for that scenario, outline or not - the
no-Examples branch (today: `new PickleScenarioCase(scenario.Name, steps)`, no tags at
all) gets this union too, not just the outline branch. For an outline row, each row's
own `scenario.Examples.TagsForRow(i)` is additionally stripped of `@` (it comes
straight from the parser with the prefix still on, same as `feature.Tags`/
`scenario.Tags` before stripping) and unioned in on top. Skipping either of these -
leaving the plain-Scenario branch untagged, or leaving a row's tags unstripped - would
silently break OR-matching and silently drop NUnit `Category` tags for whichever shape
got missed, so both must land together. The XML doc on `Tags` is updated to describe
the new, wider meaning.

`GherkinSuiteAttribute.BuildFeatureSuite` keeps its own feature+scenario union
(`tags` local) only for the outline-expansion-failure fallback test, which has no
`PickleScenarioCase` to read from; for every scenario case that built successfully it
now assigns NUnit `Category` properties straight from `scenarioCase.Tags`, dropping
the second `.Concat(...)` it does today.

`StripTagPrefix` moves to `ScenarioStepListBuilder` as an `internal static` helper
(rather than gaining a second private copy) and `GherkinSuiteAttribute` calls that one
for its own remaining feature+scenario union - both classes live in
`HamerSoft.Pickle.Editor.Execution`, and the project already prefers sharing this kind
of small helper between sibling types over duplicating it (ADR 0011).

### `HookRegistry` filtering

- Each scanned/registered hook keeps its method *and* its declared tags together
  (a small internal struct), instead of a bare `List<MethodInfo>`.
- `RunBeforeScenario`/`RunAfterScenario` gain an `IReadOnlyList<string> scenarioTags`
  parameter. Only the *public*, no-`failures` overloads (the ones existing tests call
  as `RunBeforeScenario(container)`) default it to empty, so those call sites keep
  compiling and behaving exactly as before - an untagged hook has no filter
  regardless, and a tagged hook simply never matches when no scenario tags are
  supplied. The `internal` overloads that take `List<HookFailure> failures`
  (`ScenarioRunner.Run`'s only callers) make `scenarioTags` a required, non-optional
  parameter - `(container, scenarioTags, failures)` - so a future call site added
  inside `ScenarioRunner` cannot forget to pass the scenario's tags and silently
  disable the whole feature with no compiler signal.
- A hook with no tags always runs. A hook with tags runs iff at least one of its tags
  is present in the scenario's tag set (OR, matching the Goals). Matching is an exact,
  case-sensitive string comparison - the same comparison the rest of the tag system
  (`Distinct()` on bare strings) already uses.
- `ScenarioRunner.Run` passes `scenarioCase.Tags` into both the before- and after-hook
  calls (the normal path and the abandoned-scenario `Cleanup()` path both already have
  `scenarioCase` in a closure).

### ADR

This changes a public attribute signature (`BeforeScenarioAttribute`/
`AfterScenarioAttribute`) and a public `HookRegistry` method signature - the same
scale of change ADR 0010 recorded for `PickleDisabled`. A new ADR is added:
`docs/adr/0014-tag-scoped-hooks.md`, referencing this spec.

## What's left to the builder

- Exact name/shape of the small struct pairing a hook's `MethodInfo` with its tags
  inside `HookRegistry` (not public API).
- Exact XML doc wording on the two attributes' new constructor and on
  `PickleScenarioCase.Tags`'s updated meaning.
