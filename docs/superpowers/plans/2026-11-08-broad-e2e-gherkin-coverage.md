# Broad End-to-End Gherkin Coverage Test Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add one PlayMode `.feature` file (two scenarios) that exercises `Eventually`, before/after-scenario hooks, `Background`, feature/scenario tags, a data table, a doc string, and cross-class DI all together, alongside the existing `GoldPickup.feature` in the same test assembly — closing the Phase 1 coverage gap recorded in `docs/ARCHITECTURE.md`'s "Known, accepted limitations" section and the `add-a-broad-end-to-end-gherkin-coverage-test` board card.

**Architecture:** Reuse the existing `Tests/PlayMode/EndToEnd` assembly and its single `[GherkinSuite]` marker (`PickleSmokeTests`) — no production code changes. A new `BroadCoverage.feature` sits next to `GoldPickup.feature` so the same marker fans out two feature files in one assembly for free. New step classes follow the existing `EventuallyFixturePrimingSteps`/`EventuallyFixtureCheckingSteps` pattern: a plain shared-state class resolved by constructor injection into two different step classes, proving cross-class DI through `ScenarioContainer`.

**Tech Stack:** C#, NUnit, Unity Test Framework (PlayMode), Pickle's own `[Given]`/[When]`/[Then]`/[BeforeScenario]`/`[AfterScenario]` attributes.

**Spec:** `Pickle/boards/backlog/in-progress/add-a-broad-end-to-end-gherkin-coverage-test.md` (board card); combination requirement restated verbatim in `docs/ARCHITECTURE.md` under "Known, accepted limitations (Phase 1)".

## Global Constraints

- No production code under `Editor/` changes — this is test-only.
- Never hand-author `.meta` files for the new files; the Unity Editor (or the `unity test` batchmode run used for verification below) generates them on import.
- New files follow the existing `Tests/PlayMode/EndToEnd` folder layout: features under `SampleFeatures/`, step/support classes under `SampleSteps/`.
- Verify with the real Unity Test Runner, not just a build: `unity test /home/plcbo/Projects/Unity/Pickle --mode PlayMode --filter <name>` (project root is the parent Unity project; the package is linked under its `Packages/`).

## Review Focus

- **Cross-scenario hook-count ordering.** Scenario B's assertion on `BeforeScenarioCount`/`AfterScenarioCount` only holds if Scenario A fully finishes (including its after-hook) before Scenario B's before-hook runs. Task 2 pins this down by running the whole feature file and asserting exact counts (2 before, 1 after at the point Scenario B's `Then` runs), not just "hooks ran at some point."
- **Data table includes its header row.** `PickleDataTable.Rows` is every row including the header (`item`, `quantity`), so "2 entries" is `Rows.Count - 1`, not `Rows.Count`. Task 1 pins the exact assertion.
- **Tag values are stored without `@`.** `GherkinSuiteAttribute.StripTagPrefix` strips the `@` before writing the NUnit `Category` property, so the runtime check must assert `"broad-coverage"`/`"quest"`, not `"@broad-coverage"`. Task 1's step asserts the stripped form.
- **`Eventually`'s inner-step text must be unambiguous assembly-wide.** `the quest is marked complete` must not collide with any existing step text in `Tests/PlayMode` (it doesn't — checked against `GoldPickupSteps`), or `StepRegistry.Match` throws `PickleAmbiguousStepException` instead of retrying. Task 1 picks a distinctive inner-step phrase for this reason.
- **Retry budget vs. timeout margin.** The `Eventually` inner step must fail exactly twice and pass on the third attempt, comfortably inside the declared `3 seconds` even under slower CI frame pacing. Task 1 keeps the attempt threshold at 3 (not higher) to leave margin.

---

## Task 1: Scenario A — table, doc string, cross-class DI, `Eventually`, `Background`, tags

**Files:**
- Create: `Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature`
- Create: `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageContext.cs`
- Create: `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHookLog.cs`
- Create: `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHooks.cs`
- Create: `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageArrangeSteps.cs`
- Create: `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageAssertSteps.cs`
- Test: the feature file itself, run via the Unity Test Runner (see verification steps below) — there is no separate unit-test file.

**Interfaces:**
- Produces: `BroadCoverageContext` (constructor-less, mutable fields: `InventoryRows`, `Briefing`, `Primed`, `EventuallyAttempts`) — consumed by both Task 1 step classes and unused by Task 2.
- Produces: `BroadCoverageHookLog` (static fields `BeforeScenarioCount`, `AfterScenarioCount`) — consumed by Task 2's Scenario B assertions.
- Produces: `BroadCoverageHooks` (`[BeforeScenario]`/`[AfterScenario]` instance methods incrementing the log) — no consumers beyond the hook pipeline itself.

- [ ] **Step 1: Write the feature file**

Create `Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature`:

```gherkin
@broad-coverage
Feature: Broad end-to-end coverage

  Background:
    Given the broad-coverage context is reset

  @quest
  Scenario: Completing a quest exercises tables, doc strings, DI, and eventually
    Given the quest log contains:
      | item   | quantity |
      | Potion | 2        |
      | Sword  | 1        |
    And the quest briefing is:
      """
      Defeat the dragon guarding the north pass,
      then return to the village elder for your reward.
      """
    When the quest is primed
    Then eventually the quest is marked complete within 3 seconds
    And the quest log has 2 entries
    And the quest briefing mentions "dragon"
    And the recorded test tags include "broad-coverage" and "quest"
```

- [ ] **Step 2: Run the suite to see it fail for the right reason**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --mode PlayMode --filter "Broad end-to-end coverage"`
Expected: FAIL — `PickleMissingStepException` (no step definitions exist yet). This also imports the new `.feature` file and generates its `.meta`.

- [ ] **Step 3: Implement `BroadCoverageContext` in `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageContext.cs`**

```csharp
public class BroadCoverageContext
{
    public IReadOnlyList<IReadOnlyList<string>> InventoryRows;
    public string Briefing;
    public bool Primed;
    public int EventuallyAttempts;
}
```

- [ ] **Step 4: Implement `BroadCoverageHookLog` and `BroadCoverageHooks` in their own files**

`BroadCoverageHookLog.cs`:
```csharp
public static class BroadCoverageHookLog
{
    public static int BeforeScenarioCount;
    public static int AfterScenarioCount;
}
```

`BroadCoverageHooks.cs` (uses `HamerSoft.Pickle.Editor.Execution` for the attributes):
```csharp
public class BroadCoverageHooks
{
    [BeforeScenario]
    public void Before() => BroadCoverageHookLog.BeforeScenarioCount++;

    [AfterScenario]
    public void After() => BroadCoverageHookLog.AfterScenarioCount++;
}
```

- [ ] **Step 5: Implement `BroadCoverageArrangeSteps` in `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageArrangeSteps.cs`**

Constructor-injects `BroadCoverageContext m_Context` (per-scenario DI, same pattern as `EventuallyFixturePrimingSteps`). Methods:
- `[Given("the broad-coverage context is reset")] public void ResetContext()` — sets `m_Context.Primed = false; m_Context.EventuallyAttempts = 0;`.
- `[Given("the quest log contains:")] public void GivenTheQuestLogContains(PickleDataTable table)` — `m_Context.InventoryRows = table.Rows;`.
- `[Given("the quest briefing is:")] public void GivenTheQuestBriefingIs(string docString)` — `m_Context.Briefing = docString;`.
- `[When("the quest is primed")] public void WhenTheQuestIsPrimed()` — `m_Context.Primed = true;`.

- [ ] **Step 6: Implement `BroadCoverageAssertSteps` in `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageAssertSteps.cs`**

Constructor-injects the same `BroadCoverageContext m_Context` (a different class resolving the same per-scenario instance — this is the cross-class DI proof). Methods:
- `[Then("the quest is marked complete")] public void TheQuestIsMarkedComplete()` — increments `m_Context.EventuallyAttempts`; `Assert.IsTrue(m_Context.Primed && m_Context.EventuallyAttempts >= 3, $"attempt {m_Context.EventuallyAttempts}")` (throws on attempts 1–2, passes on attempt 3 — this is the inner step `Eventually` retries; do **not** give it an `[Then]` text that collides with any step in `GoldPickupSteps`).
- `[Then("the quest log has {int} entries")] public void TheQuestLogHasEntries(int count)` — `Assert.AreEqual(count, m_Context.InventoryRows.Count - 1)` (header row excluded).
- `[Then("the quest briefing mentions {string}")] public void TheQuestBriefingMentions(string word)` — `Assert.IsTrue(m_Context.Briefing.Contains(word))`.
- `[Then("the recorded test tags include {string} and {string}")] public void TheRecordedTestTagsInclude(string first, string second)` — reads `NUnit.Framework.TestContext.CurrentContext.Test.Properties["Category"]` (an `IPropertyBag`/collection of strings) and asserts it contains both `first` and `second`.

- [ ] **Step 7: Run the suite to see it pass**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --mode PlayMode --filter "Completing a quest exercises tables, doc strings, DI, and eventually"`
Expected: PASS.

- [ ] **Step 8: Commit**

```bash
git add Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature.meta Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageContext.cs Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageContext.cs.meta Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHookLog.cs Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHookLog.cs.meta Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHooks.cs Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHooks.cs.meta Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageArrangeSteps.cs Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageArrangeSteps.cs.meta Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageAssertSteps.cs Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageAssertSteps.cs.meta
git commit -m "test: add broad-coverage scenario exercising tables, doc strings, DI, eventually, background, and tags"
```

---

## Task 2: Scenario B — hook ordering across the scenario boundary, then full-assembly verification

**Files:**
- Modify: `Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature` (append Scenario B)
- Modify: `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageAssertSteps.cs` (add the two hook-count steps)
- Modify: `docs/ARCHITECTURE.md` (remove the now-resolved "no single end-to-end test..." bullet from "Known, accepted limitations (Phase 1)")

**Interfaces:**
- Consumes: `BroadCoverageHookLog.BeforeScenarioCount`/`AfterScenarioCount` (Task 1).
- Consumes: `BroadCoverageAssertSteps`'s existing constructor-injected `m_Context` pattern — the new methods live on the same class, no new DI wiring needed.

- [ ] **Step 1: Append Scenario B to the feature file**

```gherkin
  @cleanup-check
  Scenario: The before/after scenario hooks ran exactly once per scenario
    Then the broad-coverage before-hook has run 2 times
    And the broad-coverage after-hook has run 1 time
```

- [ ] **Step 2: Run the suite to see the new scenario fail for the right reason**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --mode PlayMode --filter "hooks ran exactly once"`
Expected: FAIL — `PickleMissingStepException` (the two hook-count steps don't exist yet).

- [ ] **Step 3: Add the two hook-count steps to `BroadCoverageAssertSteps`**

- `[Then("the broad-coverage before-hook has run {int} times")] public void BeforeHookRan(int times)` — `Assert.AreEqual(times, BroadCoverageHookLog.BeforeScenarioCount)`.
- `[Then("the broad-coverage after-hook has run {int} time")] public void AfterHookRan(int times)` — `Assert.AreEqual(times, BroadCoverageHookLog.AfterScenarioCount)`.

(Two separate `[Then]` patterns because the feature text uses singular "time" for the after-hook count and plural "times" for the before-hook count — match the exact wording from Step 1.)

- [ ] **Step 4: Run the whole `BroadCoverage.feature` to confirm scenario order and counts hold**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --mode PlayMode --filter "Broad end-to-end coverage"`
Expected: PASS for both scenarios. If Scenario B's counts come back wrong (e.g. `BeforeScenarioCount == 1`), NUnit/Unity is not running the two scenarios in file order within this suite — stop and re-open the systematic-debugging skill rather than loosening the assertion.

- [ ] **Step 5: Run the full PlayMode assembly to confirm both feature files coexist in one assembly**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --mode PlayMode`
Expected: PASS — both `GoldPickup.feature` and `BroadCoverage.feature` run under the same `PickleSmokeTests` marker in the same `Tests.PlayMode` assembly.

- [ ] **Step 6: Update `docs/ARCHITECTURE.md`**

Remove the bullet "No single end-to-end test currently exercises `Eventually` + hooks + `Background` + tags + tables + doc strings + cross-class DI + multiple features in one assembly, all together." from the "Known, accepted limitations (Phase 1)" list (`docs/ARCHITECTURE.md:199-200`), since `BroadCoverage.feature` now is that test.

- [ ] **Step 7: Commit**

```bash
git add Tests/PlayMode/EndToEnd/SampleFeatures/BroadCoverage.feature Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageAssertSteps.cs docs/ARCHITECTURE.md
git commit -m "test: verify before/after-scenario hook ordering across scenarios and retire the resolved coverage-gap doc note"
```

- [ ] **Step 8: Move the board card to done**

Run: `dnj` (or the equivalent move command) to move `add-a-broad-end-to-end-gherkin-coverage-test.md` from `in-progress` to `done`.
