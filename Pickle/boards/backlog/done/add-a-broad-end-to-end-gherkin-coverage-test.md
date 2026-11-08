---
title: Add a broad end-to-end Gherkin coverage test
reporter: Ruben Hamers
priority: medium
---

## Behaviour

Flagged as a non-blocking coverage-expansion recommendation during the final whole-branch
review. Nothing end-to-end currently exercises `Eventually` + hooks + `Background` + tags +
tables + doc strings + cross-class DI + multiple features in one assembly, all together.
`GoldPickup.feature` (sync + multi-frame) and the Sphere Demo sample (real Canvas/Button,
spawn + rotate) each cover part of this, but neither is the full combination.

## Details

Implemented as `Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature` (two scenarios),
backed by `BroadCoverageContext`/`BroadCoverageArrangeSteps`/`BroadCoverageAssertSteps`/
`BroadCoverageHooks`/`BroadCoverageHookLog` in `Tests/PlayMode/EndToEnd/SampleSteps/`, alongside
the existing `GoldPickup.feature` in the same assembly (satisfying "multiple features in one
assembly" for free). Plan: `docs/superpowers/plans/2026-11-08-broad-e2e-gherkin-coverage.md`. PR:
https://github.com/HamerSoft/Pickle/pull/2.

**Scenario A** (`Completing a quest exercises tables, doc strings, DI, and eventually`):

| Step | What it does |
|---|---|
| `Given the broad-coverage context is reset` (Background) | Setup — sets `context.BackgroundRan = true`, resets `Primed`/`EventuallyAttempts` |
| `Given the quest log contains: <table>` | Setup — stores the table's rows into `context.InventoryRows` |
| `And the quest briefing is: """..."""` | Setup — stores the doc string into `context.Briefing` |
| `When the quest is primed` | Setup — sets `context.Primed = true` |
| `Then the broad-coverage background has run` | **Assertion** — `Assert.IsTrue(context.BackgroundRan)`. Proves the Background step actually executed. |
| `And eventually the quest is marked complete within 3 seconds` | **Assertion**, with real retry behavior — the inner check fails on attempts 1-2 and only passes on attempt 3, so this proves Pickle's built-in `Eventually` genuinely retries frame-by-frame rather than passing by luck. |
| `And the quest log has 2 entries` | **Assertion** — checks `InventoryRows.Count - 1 == 2` (minus the header row). Proves the data table was parsed correctly. |
| `And the quest briefing mentions "dragon"` | **Assertion** — checks the stored doc string contains that word. Proves the doc string survived intact. |
| `And the recorded test tags include "broad-coverage" and "quest"` | **Assertion** — reads NUnit's own `Category` property off the running test, not off anything the step classes set themselves. Proves `@broad-coverage`/`@quest` really became real NUnit test metadata. |

Four of the Given/When steps are "just adding things to the context" - that's the Arrange half
of Arrange/Assert. Every `Then` step is a real check against either that stored data, the Unity
Test Runner's own frame loop (`Eventually`), or NUnit's own test metadata (`Category`). Cross-class
DI (one of the required combinations) has no dedicated assertion of its own - it is proved
implicitly: if `BroadCoverageArrangeSteps` and `BroadCoverageAssertSteps` resolved different
`BroadCoverageContext` instances, `InventoryRows`/`Briefing` would read back `null` in the assert
class and the later assertions would fail.

**Scenario B** (`The before/after scenario hooks run once per scenario, in order`) verifies
`[BeforeScenario]`/`[AfterScenario]` hooks ran, via a static counter (`BroadCoverageHookLog`) two
different classes increment. It checks a relation (`after == before - 1`) rather than hard-coded
counts, because hooks run for every scenario in the assembly (not just this feature's) - an exact
count only passed in the first draft by coincidence of file/scenario order. A whole-branch review
caught this (see Rulings below) and it was fixed and re-verified by running Scenario B alone.

**Review notes:** a fresh whole-branch review (Opus) on the finished PR came back "ready to merge
with fixes" - 2 Important findings, both fixed before the PR was opened:
- The hook-count check was order-dependent (passed only because `BroadCoverage.feature` sorts
  before `GoldPickup.feature`) - replaced with the order-independent relation above, verified by
  running Scenario B alone (`--filter "hooks run once per scenario, in order"`).
- The `Background` assertion was vacuously true (checked fields already at their default values,
  so it would pass even if Background were skipped) - added the real `BackgroundRan` flag,
  confirmed the check fails for real (`Expected: True, But was: False`) before wiring it up.

6 Minor findings were deferred (not fixed): a loose `Contains("dragon")` doc-string check instead
of exact-text match; the tag check doesn't verify `cleanup-check` is absent from Scenario A; two
asserts lack failure messages; `PickleSmokeTests.cs`'s doc comment still names only
`GoldPickup.feature`; Scenario B's name could describe the order-independent check more precisely;
some ledger lines recorded "(no output)" instead of real pass counts.

## Open Questions
