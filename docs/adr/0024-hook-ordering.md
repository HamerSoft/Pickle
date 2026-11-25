# 0024. Hook ordering

**Status:** Accepted
**Date:** 2026-11-25

## Context

`HookRegistry` had no `Order` property on any hook attribute - multiple hooks of the same type
(e.g. two `[BeforeScenario]` methods in different classes) ran in whatever order the assembly scan
happened to return them. Cucumber-JVM supports an explicit `order=` on hook annotations; Reqnroll
has `Order` on its hook attributes.

This is a real pitfall once a project accumulates more than one hook class - there was no way to
guarantee, say, a logging hook runs before a state-seeding hook, other than accidentally relying on
scan order.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Decision

Every hook attribute - `[BeforeScenario]`, `[AfterScenario]`, `[BeforeStep]`, `[AfterStep]`,
`[BeforeFeature]`, `[AfterFeature]`, and the new `[BeforeTestRun]`/`[AfterTestRun]` (ADR 0027) -
gains a settable `public int Order { get; set; }`, default `0`.

- `HookEntry` grows an `Order` field, read straight from the matching attribute in `ScanMethod`
  (or passed explicitly through the manual `Add*` overloads).
- `RunHooks` sorts its snapshot (`hooks.ToArray().OrderBy(e => e.Order)`) before matching. `OrderBy`
  is a stable sort in .NET, so hooks with equal `Order` (including every hook's default of `0`)
  keep today's discovery order - existing suites with no explicit `Order` are unaffected.
- Ordering is computed independently within each hook tier's own list (`_beforeHooks`,
  `_afterSteps`, `_beforeTestRun`, ...) - it never crosses tiers, and has no interaction with tag or
  expression matching (ADR 0026) beyond being applied to whichever hooks already matched.

## Consequences

- Existing scenarios/features with no explicit `Order` are unaffected - every hook defaults to `0`
  and keeps its current discovery-order behavior.
- A hook class that mixes several tiers on one class (an established pattern in this codebase, e.g.
  a class with both a `[BeforeScenario]` and an `[AfterStep]` method) orders each tier
  independently; there is no cross-tier ordering concept.
- Ordering does not interact with tag-scoping or tag-expression matching (ADR 0026) - a hook that
  doesn't match a scenario's tags is simply never run, regardless of its `Order`.

## References

- `docs/superpowers/plans/2026-11-24-group-4-hook-system.md`
- `docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md`
- Board card: `Pickle/boards/backlog/done/add-hook-ordering-control.md`
- `Editor/Execution/HookRegistry.cs` (`HookEntry.Order`, `RunHooks`)
