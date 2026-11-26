# Group 5 - Reporting and Execution Visibility Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close all four `group-5-reporting-and-execution-visibility` backlog cards in one branch/PR: a `PickleStepStatus` enum (passed/failed/skipped/undefined), a standalone dry-run matching pass with a menu item and a CI-callable entry point, two new report formats (self-contained HTML and Cucumber Messages/NDJSON), and an `Attach(...)` API on `IStepContext`/`IScenarioContext` that writes screenshots/text attachments to disk immediately and threads them into every report format.

**Architecture:** `PickleStepResult` grows a `Status` enum alongside its existing derived `Passed` bool; `ScenarioRunner.Run`'s per-step catch site distinguishes `Undefined` (`PickleMissingStepException`) from `Failed`, and its step loop records a `Skipped` entry for every step left un-run after a failure. A new `PickleDryRun` reuses `GherkinSuiteAttribute`'s existing (now `internal`) registry-building code to walk every discovered feature/scenario/step and call `StepRegistry.Match` with no scenario execution. `IStepContext`/`IScenarioContext` each gain two `Attach` overloads, backed by a new `AttachmentStore` that writes immediately under `Logs/pickle-attachments/`; `PickleStepResult`/`PickleScenarioResult` carry the resulting `PickleAttachment` list. Two new writers (`HtmlReportWriter`, `CucumberMessagesReportWriter`) join `PrettyReportWriter` as parallel consumers of the same `ReportAccumulator.Drain()` snapshot.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), existing Pickle `Editor.Execution`/`Editor.Discovery`/`Editor.Reporting` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-25-group-5-reporting-and-execution-visibility-design.md`

## Global Constraints

- `PickleStepStatus` has exactly four values: `Passed`, `Failed`, `Skipped`, `Undefined` - no `Pending`, no new author-facing "mark this step pending" API (the reporter's explicit choice).
- `PickleAmbiguousStepException`/`PickleDisabledStepException`/`PickleInvalidStepDefinitionException` all map to `Failed`, never `Undefined` - only `PickleMissingStepException` is `Undefined`.
- `PickleStepResult.Passed` stays as a derived `Status == PickleStepStatus.Passed` property - never removed, since every existing consumer (`PrettyReportWriter`, `PickleScenarioResult.Passed`) reads it unchanged.
- Attachments are written to disk **immediately** inside `Attach()` - never buffered in memory across the run.
- `GherkinSuiteAttribute.For(Assembly)` widens from `private` to `internal` and is reused by `PickleDryRun` directly - no second, independently-written `StepRegistry`/`ScanAssembly` sequence anywhere.
- `PickleDryRun.RunAll()` (parameterless) is the only method the `Tools` menu item or a CI `-executeMethod` script calls - never `Run(Assembly)` directly from either entry point, since Unity's `-executeMethod` cannot pass a `System.Reflection.Assembly` argument.
- The Cucumber Messages writer covers `testRunStarted`/`testCase`/`testCaseStarted`/`testStepFinished`/`attachment`/`testCaseFinished`/`testRunFinished` envelopes only - not full protocol fidelity.
- The HTML report is one self-contained file - no external CSS/JS/image references; every attachment is inlined as a base64 `data:` URI.
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`, or `--mode PlayMode` for anything touching the PlayMode end-to-end fixtures) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.
- New test fixture type names must be unique within whichever of `HamerSoft.Pickle.Tests.Editor.Execution` (shared by `HookRegistryTests.cs`, `ScenarioRunnerTests.cs`, `GherkinSuiteAttributeTests.cs`) and `HamerSoft.Pickle.Tests.Editor.Reporting` (`PrettyReportCallbacksTests.cs`, `PrettyReportWriterTests.cs`) a new test is added to - do not reuse any fixture type already declared there (e.g. `RecordingSteps`, `ExplicitHooks`, `ExplicitFeatureHooks`, `ScenarioContextRecordingHooks`, `FakeTestResultAdaptor`).
- Per this project's convention, **never hand-author a `.meta` file** - only Unity's own asset import generates one correctly. New `.cs`/`.feature` files get theirs the first time any task's `unity test` run opens/refreshes the project; check `git status` before each task's commit and include a newly-appeared `.meta` opportunistically in whichever commit happens to run after that point.
- One ADR per sub-feature, continuing the numbering ADRs 0014-0019/0024-0027 already established (next available: **0028**): 0028 step statuses (Tasks 1-3), 0029 attachments (Tasks 4-5), 0030 dry-run mode (Tasks 6-7), 0031 report formats (Tasks 8-9, covering both HTML and Cucumber Messages in one ADR since they're one board card).

## Review Focus

- **A scenario with several steps left un-run after a failure must get exactly one `Skipped` `PickleStepResult` per un-run step, in order** - not just the next one, and not zero. Owned by Task 3.
- **An `[AfterScenario]` hook's own `Attach()` call, made after the step loop has already finished, must still land on `PickleScenarioResult.Attachments`** - easy to assume attachments only make sense mid-step and drop anything recorded later. Owned by Task 5.
- **A step-level attachment and a hook-level (`IScenarioContext`) attachment in the same scenario, both with a default name and the same media type, must not overwrite each other's file** - two independent counters (step vs. scenario) writing into the same scenario folder is a real collision risk unless the file name itself disambiguates which context produced it. Owned by Task 5.
- **A `.feature` file with a genuine Gherkin syntax error must not abort `PickleDryRun.RunAll()` for every other feature in the run** - one malformed file is a per-file failure to record, not a process-ending exception. Owned by Task 6.
- **`HtmlReportWriter`/`CucumberMessagesReportWriter` must produce a valid, parseable report for the common case - a scenario with zero attachments and zero failures** - not just the attachment/failure-heavy paths their own feature-proving tests exercise. Owned by Tasks 8 and 9 respectively.

---

### Task 1: `PickleStepStatus` enum and `PickleStepResult.Status`

**Files:**
- Modify: `Editor/Reporting/PickleStepResult.cs`
- Modify: `Editor/Execution/ScenarioRunner.cs` (every synthetic `new PickleStepResult(text, bool, message)` call site - sixteen in total, none of which ever pass `true`)
- Modify: `Tests/Editor/Reporting/PrettyReportWriterTests.cs` (constructor call site)
- Test: `Tests/Editor/Reporting/PickleStepResultTests.cs` (new)

**Interfaces:**
- Consumes: nothing new.
- Produces: `public enum PickleStepStatus { Passed, Failed, Skipped, Undefined }` and `PickleStepResult(string stepText, PickleStepStatus status, string failureMessage)` (three-parameter constructor - Task 5 adds a fourth, optional `attachments` parameter later). `PickleStepResult.Passed` stays public, now `=> Status == PickleStepStatus.Passed`.

- [ ] **Step 1: Write the failing test**

`Tests/Editor/Reporting/PickleStepResultTests.cs` (new file):

```csharp
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class PickleStepResultTests
    {
        [TestCase(PickleStepStatus.Passed, true)]
        [TestCase(PickleStepStatus.Failed, false)]
        [TestCase(PickleStepStatus.Skipped, false)]
        [TestCase(PickleStepStatus.Undefined, false)]
        public void Passed_IsDerivedFromStatus(PickleStepStatus status, bool expectedPassed)
        {
            var result = new PickleStepResult("a step", status, null);
            Assert.AreEqual(status, result.Status);
            Assert.AreEqual(expectedPassed, result.Passed);
        }
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Passed_IsDerivedFromStatus"`
Expected: FAIL to compile (`PickleStepStatus`/the new constructor don't exist yet).

- [ ] **Step 3: Add `PickleStepStatus` and change `PickleStepResult`**

```csharp
public enum PickleStepStatus { Passed, Failed, Skipped, Undefined }

public readonly struct PickleStepResult
{
    public PickleStepResult(string stepText, PickleStepStatus status, string failureMessage)
    {
        StepText = stepText;
        Status = status;
        FailureMessage = failureMessage;
    }

    public string StepText { get; }
    public PickleStepStatus Status { get; }
    public bool Passed => Status == PickleStepStatus.Passed;
    public string FailureMessage { get; }
}
```

In `Editor/Execution/ScenarioRunner.cs`, change every `new PickleStepResult(text, false, message)` call site to `new PickleStepResult(text, PickleStepStatus.Failed, message)` - a literal, mechanical swap (none of these sixteen call sites ever pass `true`; they are all synthetic hook-failure/abandoned-scenario entries). The one call site that computes a real bool (`stepOutcomeFailure == null`) is handled in Task 2 - leave it as `new PickleStepResult(step.Text, stepOutcomeFailure == null ? PickleStepStatus.Passed : PickleStepStatus.Failed, stepOutcomeFailure?.Message)` for now.

In `Tests/Editor/Reporting/PrettyReportWriterTests.cs`, update the two `new PickleStepResult(stepText: ..., passed: ..., failureMessage: ...)` calls to the new constructor (`passed: true` -> `PickleStepStatus.Passed`, `passed: false` -> `PickleStepStatus.Failed`).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then `PickleStepResultTests`, `PrettyReportWriterTests`, and the full `Tests/Editor/Execution` suite with no filter (confirms every existing pass/fail-only test's behavior is unchanged).
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Reporting/PickleStepResult.cs Editor/Execution/ScenarioRunner.cs \
        Tests/Editor/Reporting/PickleStepResultTests.cs Tests/Editor/Reporting/PrettyReportWriterTests.cs
git commit -m "feat: add PickleStepStatus, derive PickleStepResult.Passed from it"
```

---

### Task 2: Distinguish `Undefined` from `Failed`

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs` (the real per-step `Match` catch site, `~line 508-538`)
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: `PickleStepStatus` (Task 1), `PickleMissingStepException` (existing, `Editor/Discovery/StepRegistry.cs`).
- Produces: nothing new - this task only changes which `PickleStepStatus` value one existing call site passes.

- [ ] **Step 1: Write the failing test**

Add to `ScenarioRunnerTests.cs` (reuses the existing `RecordingSteps`/`Registry()`/`RunToEnd` helpers from group-4's additions):

```csharp
[Test]
public void Run_AnUnboundStep_RecordsUndefinedNotFailed()
{
    var hooks = new HookRegistry();
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("a step nobody defined") });
    var container = new ScenarioContainer();
    var stepResults = new List<PickleStepResult>();
    ReportAccumulator.Drain(); // clear any carry-over from a previous test

    Assert.Throws<PickleMissingStepException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", Registry(), container, hooks)));

    var recorded = ReportAccumulator.Drain().Single();
    Assert.AreEqual(PickleStepStatus.Undefined, recorded.Steps.Single().Status);
}

[Test]
public void Run_AStepThatThrows_StillRecordsFailedNotUndefined()
{
    var hooks = new HookRegistry();
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(RecordingSteps).Assembly);
    ReportAccumulator.Drain();

    Assert.Throws<AssertionException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks)));

    var recorded = ReportAccumulator.Drain().Single();
    Assert.AreEqual(PickleStepStatus.Failed, recorded.Steps.Single().Status);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Run_AnUnboundStep_RecordsUndefinedNotFailed|Run_AStepThatThrows_StillRecordsFailedNotUndefined"`
Expected: `Run_AnUnboundStep_RecordsUndefinedNotFailed` FAILs (records `Failed`, not `Undefined`); `Run_AStepThatThrows_StillRecordsFailedNotUndefined` already PASSes (sanity check that it doesn't regress).

- [ ] **Step 3: Compute the real status at the per-step call site**

In `ScenarioRunner.Run`'s step loop, replace the placeholder from Task 1 with:

```csharp
var status = stepOutcomeFailure == null ? PickleStepStatus.Passed
    : stepOutcomeFailure is PickleMissingStepException ? PickleStepStatus.Undefined
    : PickleStepStatus.Failed;
stepResults.Add(new PickleStepResult(step.Text, status, stepOutcomeFailure?.Message));
```

`PickleAmbiguousStepException`/`PickleDisabledStepException`/`PickleInvalidStepDefinitionException` all fall through to `Failed`, unchanged from today.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `ScenarioRunnerTests` fixture with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: record an unbound step as Undefined instead of Failed"
```

---

### Task 3: `Skipped` entries for steps left un-run after a failure

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs` (the step loop, `foreach (var step in scenarioCase.Steps)` -> indexed)
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`
- Create: `docs/adr/0028-step-statuses.md`

**Interfaces:**
- Consumes: `PickleStepStatus` (Task 1), the `Undefined` distinction (Task 2).
- Produces: nothing new - closes the group of step-status work; this is the last task before ADR 0028.

- [ ] **Step 1: Write the failing test**

Add to `ScenarioRunnerTests.cs`:

```csharp
[Test]
public void Run_AFailingStep_RecordsEveryRemainingStepAsSkipped()
{
    RecordingSteps.Calls.Clear();
    var hooks = new HookRegistry();
    var scenarioCase = new PickleScenarioCase("t", new[]
    {
        Step("step three fails"), Step("step one"), Step("step one"),
    });
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(RecordingSteps).Assembly);
    ReportAccumulator.Drain();

    Assert.Throws<AssertionException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks)));

    var steps = ReportAccumulator.Drain().Single().Steps;
    Assert.AreEqual(3, steps.Count);
    Assert.AreEqual(PickleStepStatus.Failed, steps[0].Status);
    Assert.AreEqual(PickleStepStatus.Skipped, steps[1].Status);
    Assert.AreEqual(PickleStepStatus.Skipped, steps[2].Status);
    CollectionAssert.IsEmpty(RecordingSteps.Calls, "a Skipped step's own method must never run");
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Run_AFailingStep_RecordsEveryRemainingStepAsSkipped"`
Expected: FAIL (`steps.Count` is 1 today - the two remaining steps are silently absent, not recorded).

- [ ] **Step 3: Convert the step loop to an indexed loop and record `Skipped` entries**

Change `foreach (var step in scenarioCase.Steps)` to an indexed `for (var stepIndex = 0; stepIndex < scenarioCase.Steps.Count; stepIndex++)` (`var step = scenarioCase.Steps[stepIndex];` as the loop's first line, everything else in the loop body unchanged). After the loop's existing `if (failure != null) break;`, once the loop has exited (whether by `break` or by finishing normally), add every remaining step the break skipped:

```csharp
for (var remaining = stepIndex + 1; failure != null && remaining < scenarioCase.Steps.Count; remaining++)
{
    stepResults.Add(new PickleStepResult(scenarioCase.Steps[remaining].Text, PickleStepStatus.Skipped, null));
}
```

placed immediately after the `for` loop's own closing brace (not inside it - this runs once, after the loop has already exited).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `ScenarioRunnerTests` fixture with no filter (confirms a scenario with no failure records no `Skipped` entries, and every existing failure-path test's step count is unaffected).
Expected: PASS on all.

- [ ] **Step 5: Write ADR 0028**

`docs/adr/0028-step-statuses.md`, following the existing ADR format (`# 0028. Step statuses` / `**Status:**` / `**Date:**` / `## Context` / `## Decision` / `## Consequences` / `## References`), summarizing Tasks 1-3's decisions (the four-value enum, the `Undefined`/`Failed` boundary, `Skipped` entries) and referencing the design doc.

- [ ] **Step 6: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs docs/adr/0028-step-statuses.md
git commit -m "feat: record every un-run step after a failure as Skipped"
```

---

### Task 4: `PickleAttachment` and `AttachmentStore`

**Files:**
- Create: `Editor/Reporting/PickleAttachment.cs`
- Create: `Editor/Reporting/AttachmentStore.cs`
- Test: `Tests/Editor/Reporting/AttachmentStoreTests.cs` (new)

**Interfaces:**
- Consumes: nothing new.
- Produces:
  ```csharp
  public readonly struct PickleAttachment
  {
      public PickleAttachment(string name, string mediaType, string path);
      public string Name { get; }
      public string MediaType { get; }
      public string Path { get; }
  }
  ```
  ```csharp
  internal static class AttachmentStore
  {
      internal static PickleAttachment Save(string scenarioName, string scope, int index, byte[] data, string mediaType, string name);
      internal static PickleAttachment SaveFromFile(string scenarioName, string scope, int index, string filePath, string name);
  }
  ```
  Task 5 is the only consumer, calling with `scope` literally `"step"` or `"scenario"`.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Reporting/AttachmentStoreTests.cs` (new file):

```csharp
using System.IO;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;
using UnityEngine;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class AttachmentStoreTests
    {
        [Test]
        public void Save_WritesTheExactBytes_UnderTheScenarioFolder_WithTheMediaTypesExtension()
        {
            var data = new byte[] { 1, 2, 3 };
            var attachment = AttachmentStore.Save("My Scenario", "step", 0, data, "image/png", "shot");

            StringAssert.Contains(Path.Combine("pickle-attachments", "My_Scenario"), attachment.Path);
            StringAssert.EndsWith(".png", attachment.Path);
            Assert.AreEqual("image/png", attachment.MediaType);
            Assert.AreEqual("shot", attachment.Name);
            CollectionAssert.AreEqual(data, File.ReadAllBytes(attachment.Path));
        }

        [Test]
        public void Save_SanitizesInvalidFileNameCharacters_InScenarioAndName()
        {
            var attachment = AttachmentStore.Save("Scenario: with / bad * chars", "scenario", 0,
                new byte[] { 1 }, "text/plain", "a/b:c");

            Assert.IsFalse(attachment.Path.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                            && Path.GetFileName(attachment.Path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0);
            Assert.DoesNotThrow(() => File.ReadAllBytes(attachment.Path));
        }

        [Test]
        public void Save_UnknownMediaType_FallsBackToABinExtension()
        {
            var attachment = AttachmentStore.Save("S", "step", 0, new byte[] { 1 }, "application/x-unknown", null);
            StringAssert.EndsWith(".bin", attachment.Path);
        }

        [Test]
        public void Save_StepAndScenarioScopesForTheSameIndex_NeverCollide()
        {
            var step = AttachmentStore.Save("S", "step", 0, new byte[] { 1 }, "image/png", null);
            var scenario = AttachmentStore.Save("S", "scenario", 0, new byte[] { 2 }, "image/png", null);

            Assert.AreNotEqual(step.Path, scenario.Path);
            Assert.AreEqual(1, File.ReadAllBytes(step.Path)[0]);
            Assert.AreEqual(2, File.ReadAllBytes(scenario.Path)[0]);
        }

        [Test]
        public void SaveFromFile_ReadsTheFile_AndInfersMediaTypeFromItsExtension()
        {
            var sourcePath = Path.Combine(Application.temporaryCachePath, "attachment-store-test-source.png");
            File.WriteAllBytes(sourcePath, new byte[] { 9, 9, 9 });

            var attachment = AttachmentStore.SaveFromFile("S", "step", 0, sourcePath, null);

            Assert.AreEqual("image/png", attachment.MediaType);
            CollectionAssert.AreEqual(new byte[] { 9, 9, 9 }, File.ReadAllBytes(attachment.Path));
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "AttachmentStoreTests"`
Expected: FAIL to compile (`PickleAttachment`/`AttachmentStore` don't exist yet).

- [ ] **Step 3: Implement `PickleAttachment` and `AttachmentStore`**

`Editor/Reporting/PickleAttachment.cs`:

```csharp
namespace HamerSoft.Pickle.Editor.Reporting
{
    public readonly struct PickleAttachment
    {
        public PickleAttachment(string name, string mediaType, string path)
        {
            Name = name;
            MediaType = mediaType;
            Path = path;
        }

        public string Name { get; }
        public string MediaType { get; }
        public string Path { get; }
    }
}
```

`Editor/Reporting/AttachmentStore.cs` - base folder `Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-attachments"))` (same `<project>/Logs/...` convention `PrettyReportCallbacks.ReportPath` already uses), file name `<index:000>-<scope>-<sanitized name or "attachment">.<ext>` under a `<sanitized scenarioName>` subfolder. Sanitize by replacing every `Path.GetInvalidFileNameChars()` occurrence with `_`. Media-type/extension lookup (both directions), at minimum:

```csharp
private static readonly Dictionary<string, string> ExtensionsByMediaType = new()
{
    ["image/png"] = ".png",
    ["image/jpeg"] = ".jpg",
    ["text/plain"] = ".txt",
};
private const string DefaultExtension = ".bin";
```

(the inverse table for `SaveFromFile`'s extension -> media-type lookup, default `application/octet-stream` when the file's extension isn't recognized - more entries than these three/four can be added later with no interface change, see the design doc's own "What's left to the builder"). `Save` creates the scenario subfolder if missing and writes `data` with `File.WriteAllBytes`. `SaveFromFile` reads `File.ReadAllBytes(filePath)`, infers `mediaType` from `Path.GetExtension(filePath)`, and calls through to the same write logic `Save` uses (do not duplicate the write/sanitize/path-building code in two places).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Reporting/PickleAttachment.cs Editor/Reporting/AttachmentStore.cs Tests/Editor/Reporting/AttachmentStoreTests.cs
git commit -m "feat: add PickleAttachment and AttachmentStore, writing attachments to disk immediately"
```

---

### Task 5: `Attach` on `IStepContext`/`IScenarioContext`

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs` (`IStepContext`, `IScenarioContext`, `PickleStepContext`, `PickleScenarioContext`, the per-step reset block, `Record()`, `RunAfterFeatureAndRecord`)
- Modify: `Editor/Reporting/PickleStepResult.cs` (fourth, optional constructor parameter)
- Modify: `Editor/Reporting/PickleScenarioResult.cs` (new `Attachments` property)
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`
- Create: `docs/adr/0029-attachments.md`

**Interfaces:**
- Consumes: `PickleAttachment`, `AttachmentStore.Save`/`SaveFromFile` (Task 4).
- Produces: `IStepContext.Attach(byte[] data, string mediaType, string name = null)` / `Attach(string filePath, string name = null)`, mirrored on `IScenarioContext`. `PickleStepResult`'s fourth constructor parameter `IReadOnlyList<PickleAttachment> attachments = null` (defaults to empty for every existing three-argument call site). `PickleScenarioResult.Attachments` (`List<PickleAttachment>`, settable, defaults to an empty list).

- [ ] **Step 1: Write the failing tests**

Add to `ScenarioRunnerTests.cs`:

```csharp
/// <summary>Constructor-injects IStepContext, mirroring ContextRecordingHooks' existing precedent - step/hook
/// methods themselves take no DI parameters, only what the step text's own Cucumber Expression supplies.</summary>
class AttachingSteps
{
    private readonly IStepContext _context;
    public AttachingSteps(IStepContext context) => _context = context;

    [Given(@"^a step that attaches a file$")]
    public void AttachOnce() => _context.Attach(new byte[] { 1, 2 }, "image/png", "shot");

    [Given(@"^a step that attaches twice$")]
    public void AttachTwice()
    {
        _context.Attach(new byte[] { 1 }, "image/png");
        _context.Attach(new byte[] { 2 }, "image/png");
    }

    [Given(@"^a step that attaches nothing$")]
    public void AttachNothing() { }

    [Given(@"^a step that attaches with no name$")]
    public void AttachWithNoName() => _context.Attach(new byte[] { 4 }, "image/png");
}

/// <summary>Constructor-injects IScenarioContext and attaches only when the scenario failed, mirroring the
/// card's own "capture a screenshot only on failure" motivating case.</summary>
class ScreenshotOnFailureHook
{
    private readonly IScenarioContext _context;
    public ScreenshotOnFailureHook(IScenarioContext context) => _context = context;
    public void After()
    {
        if (_context.Passed == false)
            _context.Attach(new byte[] { 9 }, "image/png", "failure");
    }
}

/// <summary>A step and an [AfterScenario] hook that both attach with no name, same media type - the
/// step/scenario scope-prefix collision case. Neither depends on the scenario failing.</summary>
class UnconditionalAttachingHook
{
    private readonly IScenarioContext _context;
    public UnconditionalAttachingHook(IScenarioContext context) => _context = context;
    public void After() => _context.Attach(new byte[] { 3 }, "image/png");
}
```

```csharp
[Test]
public void Attach_OnAStep_RecordsThePickleAttachment_OnThatStepsOwnResult()
{
    var hooks = new HookRegistry();
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(AttachingSteps).Assembly);
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("a step that attaches a file") });
    ReportAccumulator.Drain();

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks));

    var attachment = ReportAccumulator.Drain().Single().Steps.Single().Attachments.Single();
    Assert.AreEqual("shot", attachment.Name);
    Assert.AreEqual("image/png", attachment.MediaType);
    CollectionAssert.AreEqual(new byte[] { 1, 2 }, File.ReadAllBytes(attachment.Path));
}

[Test]
public void Attach_IsClearedBetweenSteps_ButTheFileCounterIsNot()
{
    var hooks = new HookRegistry();
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(AttachingSteps).Assembly);
    var scenarioCase = new PickleScenarioCase("t", new[]
    {
        Step("a step that attaches twice"), Step("a step that attaches nothing"),
    });
    ReportAccumulator.Drain();

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks));

    var steps = ReportAccumulator.Drain().Single().Steps;
    Assert.AreEqual(2, steps[0].Attachments.Count);
    CollectionAssert.IsEmpty(steps[1].Attachments, "a later step must not see an earlier step's attachments");
    // The two files from step 0 must themselves be distinct (the per-scenario counter advanced, not reset).
    Assert.AreNotEqual(steps[0].Attachments[0].Path, steps[0].Attachments[1].Path);
}

[Test]
public void Attach_OnIScenarioContext_FromAnAfterScenarioHook_RecordsOnTheScenarioResult()
{
    var hooks = new HookRegistry();
    hooks.AddAfterScenario(typeof(ScreenshotOnFailureHook).GetMethod(nameof(ScreenshotOnFailureHook.After)));
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("step three fails") });
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(RecordingSteps).Assembly);
    ReportAccumulator.Drain();

    Assert.Throws<AssertionException>(() =>
        RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks)));

    var scenario = ReportAccumulator.Drain().Single();
    Assert.AreEqual("failure", scenario.Attachments.Single().Name);
}

[Test]
public void Attach_FromAStepAndFromAnAfterScenarioHook_InTheSameScenario_DoNotCollide()
{
    var hooks = new HookRegistry();
    hooks.AddAfterScenario(typeof(UnconditionalAttachingHook).GetMethod(nameof(UnconditionalAttachingHook.After)));
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(AttachingSteps).Assembly);
    var scenarioCase = new PickleScenarioCase("t", new[] { Step("a step that attaches with no name") });
    ReportAccumulator.Drain();

    RunToEnd(ScenarioRunner.Run(scenarioCase, "F", registry, new ScenarioContainer(), hooks));

    var scenario = ReportAccumulator.Drain().Single();
    var stepAttachment = scenario.Steps.Single().Attachments.Single();
    var scenarioAttachment = scenario.Attachments.Single();
    Assert.AreNotEqual(stepAttachment.Path, scenarioAttachment.Path);
    Assert.AreEqual(4, File.ReadAllBytes(stepAttachment.Path)[0]);
    Assert.AreEqual(3, File.ReadAllBytes(scenarioAttachment.Path)[0]);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "Attach_OnAStep_RecordsThePickleAttachment_OnThatStepsOwnResult|Attach_IsClearedBetweenSteps_ButTheFileCounterIsNot|Attach_OnIScenarioContext_FromAnAfterScenarioHook_RecordsOnTheScenarioResult"`
Expected: FAIL to compile (`Attach`/`Attachments` don't exist yet).

- [ ] **Step 3: Implement `Attach` and thread attachments through**

`IStepContext`/`IScenarioContext` each gain:

```csharp
void Attach(byte[] data, string mediaType, string name = null);
void Attach(string filePath, string name = null);
```

`PickleStepContext` gains a constructor parameter for the scenario's name (needed only for the attachment folder, since `PickleStepContext` otherwise has no scenario reference), a `List<PickleAttachment> Attachments` that **resets to a new empty list at the same point `Step`/`Passed`/`Failure` are already reset per-step**, and a private `int _attachmentCount` field that is **never reset** (it lives for the whole scenario, since one `PickleStepContext` instance is reused across every step):

```csharp
private sealed class PickleStepContext : IStepContext
{
    private readonly string _scenarioName;
    private int _attachmentCount;
    public PickleStepContext(string scenarioName) => _scenarioName = scenarioName;
    public PickleStep Step { get; set; }
    public bool? Passed { get; set; }
    public Exception Failure { get; set; }
    public List<PickleAttachment> Attachments { get; set; } = new();
    public void Attach(byte[] data, string mediaType, string name = null) =>
        Attachments.Add(AttachmentStore.Save(_scenarioName, "step", _attachmentCount++, data, mediaType, name));
    public void Attach(string filePath, string name = null) =>
        Attachments.Add(AttachmentStore.SaveFromFile(_scenarioName, "step", _attachmentCount++, filePath, name));
}
```

Update `new PickleStepContext()` (the step-loop one, `~ScenarioRunner.cs:420`) to `new PickleStepContext(scenarioCase.TestName)`; the forced-`AfterFeature` backstop's `new PickleStepContext()` (`~ScenarioRunner.cs:694`) becomes `new PickleStepContext(feature.FeatureName)` (there is no one scenario it's "for", mirroring how its `PickleScenarioContext` already uses a synthetic name). At the existing per-step reset point, add `stepContext.Attachments = new List<PickleAttachment>();` alongside the existing `stepContext.Step = step; stepContext.Passed = null; stepContext.Failure = null;`. At the real per-step `PickleStepResult` construction (Task 2's call site), pass `stepContext.Attachments` as the fourth argument.

`PickleScenarioContext` gains the same two `Attach` overloads and its own `List<PickleAttachment> Attachments { get; } = new();` plus `private int _attachmentCount;` (no reset needed - one instance per scenario, never reused across steps), using `"scenario"` as the `scope` argument. At each of `Record()`'s `new PickleScenarioResult { ... }` (`~ScenarioRunner.cs:324`) and `RunAfterFeatureAndRecord`'s own (`~ScenarioRunner.cs:744`), add `Attachments = scenarioContext.Attachments` - for `RunAfterFeatureAndRecord`, first assign its inline `new PickleScenarioContext(...)` to a local variable (`var scenarioContext = new PickleScenarioContext("[AfterFeature, forced]", feature.FeatureTags); container.Register<IScenarioContext>(scenarioContext);`) so Step's own closing block can read `scenarioContext.Attachments`. `RunLevelHookAndRecord`'s own `PickleScenarioResult` (`~ScenarioRunner.cs:280`, for `[BeforeTestRun]`/`[AfterTestRun]`) is **not** touched - there is no `IScenarioContext` at that tier, so its `Attachments` stays the default empty list.

`PickleStepResult` gains the fourth parameter:

```csharp
public PickleStepResult(string stepText, PickleStepStatus status, string failureMessage,
    IReadOnlyList<PickleAttachment> attachments = null)
{
    StepText = stepText;
    Status = status;
    FailureMessage = failureMessage;
    Attachments = attachments ?? Array.Empty<PickleAttachment>();
}
public IReadOnlyList<PickleAttachment> Attachments { get; }
```

`PickleScenarioResult` gains `public List<PickleAttachment> Attachments { get; set; } = new();`.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2, plus `Attach_FromAStepAndFromAnAfterScenarioHook_InTheSameScenario_DoNotCollide`, on both editors, then the full `ScenarioRunnerTests` fixture with no filter.
Expected: PASS on all.

- [ ] **Step 5: Write ADR 0029**

`docs/adr/0029-attachments.md`, same format as 0028, summarizing the `Attach` API shape, the write-immediately decision, and the step/scenario scope-prefix collision fix, referencing the design doc.

- [ ] **Step 6: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Editor/Reporting/PickleStepResult.cs Editor/Reporting/PickleScenarioResult.cs \
        Tests/Editor/Execution/ScenarioRunnerTests.cs docs/adr/0029-attachments.md
git commit -m "feat: add Attach to IStepContext/IScenarioContext, recorded on the step/scenario result"
```

---

### Task 6: `PickleDryRun.Run(Assembly)`

**Files:**
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (`For` from `private` to `internal`)
- Create: `Editor/Execution/PickleDryRun.cs`
- Test: `Tests/Editor/Execution/PickleDryRunTests.cs` (new)

**Interfaces:**
- Consumes: `GherkinSuiteAttribute.For(Assembly)` (now `internal`), `FeatureFileLocator.FindFeatureFiles`, `GherkinDocumentLoader.Load`, `ScenarioStepListBuilder.Build`, `MissingStepSnippetGenerator.Generate` (all existing).
- Produces:
  ```csharp
  public static class PickleDryRun
  {
      public static PickleDryRunReport Run(Assembly testAssembly);
  }
  public readonly struct PickleDryRunReport
  {
      public PickleDryRunReport(bool success, IReadOnlyList<PickleDryRunFailure> failures);
      public bool Success { get; }
      public IReadOnlyList<PickleDryRunFailure> Failures { get; }
  }
  public readonly struct PickleDryRunFailure
  {
      public PickleDryRunFailure(string featureName, string scenarioName, string stepText, Exception exception);
      public string FeatureName { get; }
      public string ScenarioName { get; } // null for a feature-level (parse) failure
      public string StepText { get; } // null for a feature-level (parse) failure
      public Exception Exception { get; }
  }
  ```
  Task 7 is the only consumer of `Run`.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Execution/PickleDryRunTests.cs` (new file) needs its own temp `.feature` file on disk under this test assembly's folder, mirroring `GherkinSuiteAttributeTests.cs`'s existing `WriteTempFeature`/`DeleteTempFeature` helper pair (reuse them if `internal`/accessible from this new test file in the same namespace; otherwise copy the same pattern locally):

```csharp
using System;
using System.Linq;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    class DryRunMarker { } // the test assembly, used as PickleDryRun.Run's target - no [GherkinSuite] needed, Run takes the assembly directly.

    public class PickleDryRunTests
    {
        [Test]
        public void Run_EveryStepMatches_ReportsSuccess()
        {
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: F\n  Scenario: S\n    Given step one\n");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsTrue(report.Success);
                CollectionAssert.IsEmpty(report.Failures);
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_AnUnboundStep_ReportsAnUndefinedFailure_WithASnippet()
        {
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: F\n  Scenario: S\n    Given a step nobody will ever define\n");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsFalse(report.Success);
                var failure = report.Failures.Single();
                Assert.AreEqual("F", failure.FeatureName);
                Assert.AreEqual("S", failure.ScenarioName);
                Assert.IsInstanceOf<PickleMissingStepException>(failure.Exception);
                StringAssert.Contains("[Given(", ((PickleMissingStepException)failure.Exception).Snippet);
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_AMalformedFeatureFile_ReportsAFeatureLevelFailure_WithNoScenarioOrStepText()
        {
            var path = WriteTempFeature(typeof(DryRunMarker).Assembly, "not a valid feature file at all {{{");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsFalse(report.Success);
                var failure = report.Failures.Single();
                Assert.IsNull(failure.ScenarioName);
                Assert.IsNull(failure.StepText);
                Assert.IsInstanceOf<PickleParseException>(failure.Exception);
            }
            finally { DeleteTempFeature(path); }
        }

        [Test]
        public void Run_AMalformedFeatureFile_StillReportsOtherFeatureFilesInTheSameAssembly()
        {
            var malformed = WriteTempFeature(typeof(DryRunMarker).Assembly, "not a valid feature file at all {{{");
            var valid = WriteTempFeature(typeof(DryRunMarker).Assembly,
                "Feature: G\n  Scenario: S\n    Given a different step nobody will ever define\n");
            try
            {
                var report = PickleDryRun.Run(typeof(DryRunMarker).Assembly);
                Assert.IsTrue(report.Failures.Any(f => f.ScenarioName == null), "the malformed file's own failure");
                Assert.IsTrue(report.Failures.Any(f => f.FeatureName == "G"), "a later, valid file must still be processed");
            }
            finally { DeleteTempFeature(malformed); DeleteTempFeature(valid); }
        }

        [Test]
        public void Run_NeverExecutesTheStepsOwnMethod()
        {
            RecordingSteps.Calls.Clear();
            var path = WriteTempFeature(typeof(RecordingSteps).Assembly, "Feature: F\n  Scenario: S\n    Given step one\n");
            try
            {
                PickleDryRun.Run(typeof(RecordingSteps).Assembly);
                CollectionAssert.IsEmpty(RecordingSteps.Calls);
            }
            finally { DeleteTempFeature(path); }
        }
    }
}
```

(Builder note: `WriteTempFeature`/`DeleteTempFeature` already exist as private helpers on `GherkinSuiteAttributeTests` - widen them to `internal static` there, in the same partial-free way, or duplicate the same two-line implementation locally; either is fine, pick whichever keeps the diff smaller.)

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "PickleDryRunTests"` (covers every test in the fixture, including the malformed-file isolation test added above)
Expected: FAIL to compile (`PickleDryRun` doesn't exist yet).

- [ ] **Step 3: Widen `GherkinSuiteAttribute.For` and implement `PickleDryRun.Run`**

In `Editor/Execution/GherkinSuiteAttribute.cs`, change `static StepAndHookRegistries For(Assembly testAssembly)` to `internal static StepAndHookRegistries For(Assembly testAssembly)` (the nested nested `StepAndHookRegistries` type and its `Steps` property must also be at least `internal` for this to compile - widen only as far as needed, no further).

`Editor/Execution/PickleDryRun.cs`:

```csharp
public static class PickleDryRun
{
    public static PickleDryRunReport Run(Assembly testAssembly)
    {
        var registry = GherkinSuiteAttribute.For(testAssembly).Steps;
        var failures = new List<PickleDryRunFailure>();

        foreach (var path in FeatureFileLocator.FindFeatureFiles(testAssembly))
        {
            PickleFeature feature;
            try { feature = GherkinDocumentLoader.Load(path); }
            catch (PickleParseException e)
            {
                failures.Add(new PickleDryRunFailure(Path.GetFileNameWithoutExtension(path), null, null, e));
                continue;
            }

            foreach (var scenario in feature.Scenarios)
            foreach (var scenarioCase in ScenarioStepListBuilder.Build(feature, scenario))
            foreach (var step in scenarioCase.Steps)
            {
                try { registry.Match(step.Text); }
                catch (Exception e)
                {
                    if (e is PickleMissingStepException missing)
                        missing.Snippet = MissingStepSnippetGenerator.Generate(step.Keyword, step.Text);
                    failures.Add(new PickleDryRunFailure(feature.Name, scenario.Name, step.Text, e));
                }
            }
        }

        return new PickleDryRunReport(failures.Count == 0, failures);
    }
}
```

(`PickleDryRunReport`/`PickleDryRunFailure` constructors follow the same shape as every other result struct in this codebase - positional, all properties set once.)

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Editor/Execution/PickleDryRun.cs Tests/Editor/Execution/PickleDryRunTests.cs
git commit -m "feat: add PickleDryRun.Run, a standalone step-matching pass with no scenario execution"
```

---

### Task 7: `PickleDryRun.RunAll()` and the `Tools` menu item

**Files:**
- Modify: `Editor/Execution/PickleDryRun.cs` (`RunAll`, aggregation)
- Create: `Editor/Tooling/DryRunMenu.cs` (or alongside `FeatureFileBrowserWindow.cs` in `Editor/Tooling/FeatureBrowser/` - builder's call, matching whichever existing folder convention fits best)
- Test: `Tests/Editor/Execution/PickleDryRunTests.cs`
- Create: `docs/adr/0030-dry-run-mode.md`

**Interfaces:**
- Consumes: `PickleDryRun.Run(Assembly)` (Task 6), `GherkinSuiteAttribute` (existing, as the marker type `RunAll` reflects for).
- Produces: `public static PickleDryRunReport RunAll()` on `PickleDryRun` - the one method both the menu item and a CI `-executeMethod` script call.

- [ ] **Step 1: Write the failing test**

Add to `PickleDryRunTests.cs`:

```csharp
[Test]
public void RunAll_AggregatesEveryAssemblyCarryingAGherkinSuiteMarker()
{
    // GherkinSuiteAttributeTests.cs declares `[GherkinSuite] abstract class MarkerForTest { }` directly in
    // this same test assembly - RunAll's reflection (IsDefined(..., inherit: false)) finds it there without
    // being told which assembly to look in, so the temp feature below is enough on its own.
    var path = WriteTempFeature(typeof(DryRunMarker).Assembly,
        "Feature: F\n  Scenario: S\n    Given a step nobody will ever define\n");
    try
    {
        var report = PickleDryRun.RunAll();
        Assert.IsFalse(report.Success);
        Assert.IsTrue(report.Failures.Any(f => f.FeatureName == "F"));
    }
    finally { DeleteTempFeature(path); }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "RunAll_AggregatesEveryAssemblyCarryingAGherkinSuiteMarker"`
Expected: FAIL to compile (`RunAll` doesn't exist yet).

- [ ] **Step 3: Implement `RunAll` and the menu item**

```csharp
public static PickleDryRunReport RunAll()
{
    var failures = new List<PickleDryRunFailure>();
    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
    {
        if (assembly.IsDynamic) continue;
        Type[] types;
        try { types = assembly.GetTypes(); }
        catch (ReflectionTypeLoadException) { continue; }
        if (!types.Any(t => t.IsDefined(typeof(GherkinSuiteAttribute), inherit: false)))
            continue;
        failures.AddRange(Run(assembly).Failures);
    }
    return new PickleDryRunReport(failures.Count == 0, failures);
}
```

New menu item (pick the file location per the Files note above):

```csharp
[MenuItem("Tools/HamerSoft/Pickle/Dry Run")]
private static void RunDryRunFromMenu()
{
    var report = PickleDryRun.RunAll();
    if (report.Success) { Debug.Log("Pickle dry run: every step resolves to a binding."); return; }
    foreach (var f in report.Failures)
        Debug.LogError(f.ScenarioName == null
            ? $"Pickle dry run: {f.FeatureName} failed to parse - {f.Exception.Message}"
            : $"Pickle dry run: {f.FeatureName} / {f.ScenarioName} / \"{f.StepText}\" - {f.Exception.Message}");
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `PickleDryRunTests` fixture with no filter.
Expected: PASS on all.

- [ ] **Step 5: Write ADR 0030**

`docs/adr/0030-dry-run-mode.md`, summarizing the `Run`/`RunAll` split, the `GherkinSuiteAttribute.For` reuse, and the menu item/CI entry point, referencing the design doc.

- [ ] **Step 6: Commit**

```bash
git add Editor/Execution/PickleDryRun.cs Editor/Tooling/ Tests/Editor/Execution/PickleDryRunTests.cs docs/adr/0030-dry-run-mode.md
git commit -m "feat: add PickleDryRun.RunAll and a Tools menu item, the one CI/menu entry point"
```

---

### Task 8: `HtmlReportWriter`

**Files:**
- Create: `Editor/Reporting/HtmlReportWriter.cs`
- Modify: `Editor/Reporting/PrettyReportCallbacks.cs` (`RunFinished`, one more `WriteToFile` call)
- Test: `Tests/Editor/Reporting/HtmlReportWriterTests.cs` (new)
- Test: `Tests/Editor/Reporting/PrettyReportCallbacksTests.cs`

**Interfaces:**
- Consumes: `PickleScenarioResult`/`PickleStepResult` (with `Status`/`Attachments`, Tasks 1-5), `ReportAccumulator.Drain()` (existing, unchanged).
- Produces: `public static class HtmlReportWriter { public static string Format(IReadOnlyList<PickleScenarioResult> results); public static void WriteToFile(IReadOnlyList<PickleScenarioResult> results, string filePath); }` - the same shape as `PrettyReportWriter`.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Reporting/HtmlReportWriterTests.cs` (new file):

```csharp
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class HtmlReportWriterTests
    {
        [Test]
        public void Format_ListsFeatureScenarioAndEachStepsStatus()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "Inventory pickup",
                ScenarioTestName = "Player picks up a gold coin",
                Steps = new List<PickleStepResult>
                {
                    new("the player is standing next to a gold coin", PickleStepStatus.Passed, null),
                    new("the player interacts with the coin", PickleStepStatus.Undefined, "no step definition found"),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("Inventory pickup", html);
            StringAssert.Contains("Player picks up a gold coin", html);
            StringAssert.Contains("no step definition found", html);
            StringAssert.Contains("Undefined", html);
        }

        [Test]
        public void Format_AStepWithAnAttachment_EmbedsItAsBase64()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "html-writer-test.png");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null,
                        new[] { new PickleAttachment("shot", "image/png", path) }),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("data:image/png;base64,", html);
        }

        [Test]
        public void Format_AScenarioWithNoStepsAndNoAttachments_StillProducesValidOutput()
        {
            var result = new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() };
            Assert.DoesNotThrow(() => HtmlReportWriter.Format(new[] { result }));
        }
    }
}
```

Add to `PrettyReportCallbacksTests.cs`:

```csharp
[Test]
public void RunFinished_AlsoWritesTheHtmlReport()
{
    new PrettyReportCallbacks.Callbacks().RunFinished(null);
    var htmlPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.html"));
    Assert.IsTrue(File.Exists(htmlPath));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "HtmlReportWriterTests|RunFinished_AlsoWritesTheHtmlReport"`
Expected: FAIL to compile (`HtmlReportWriter` doesn't exist yet).

- [ ] **Step 3: Implement `HtmlReportWriter` and wire it into `RunFinished`**

`Editor/Reporting/HtmlReportWriter.cs` follows `PrettyReportWriter`'s exact shape (`Format`/`WriteToFile`). One self-contained `<html>` document, no external references: one block per feature, one per scenario (status-colored - pick any clear, distinct color per `PickleStepStatus`, builder's call), one line per step with its `StepText`/`FailureMessage`. For each step's (and, separately, the scenario's own) `Attachments`: read `File.ReadAllBytes(attachment.Path)`, base64-encode it (`Convert.ToBase64String`), and emit `<img src="data:{mediaType};base64,{base64}">` when `MediaType` starts with `"image/"`, otherwise a `<a download="...">` link with the same `data:` URI.

In `Editor/Reporting/PrettyReportCallbacks.cs`, add a second fixed path (`Logs/pickle-report.html`, same `Application.dataPath`-relative construction as `ReportPath`) and a second `WriteToFile` call in `RunFinished`, right after the existing `PrettyReportWriter.WriteToFile` call, both reading the same already-drained `ReportAccumulator.Drain()` result (drain once, pass the same list to both writers - do not call `Drain()` twice).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `Tests/Editor/Reporting` suite with no filter.
Expected: PASS on all.

- [ ] **Step 5: Commit**

```bash
git add Editor/Reporting/HtmlReportWriter.cs Editor/Reporting/PrettyReportCallbacks.cs \
        Tests/Editor/Reporting/HtmlReportWriterTests.cs Tests/Editor/Reporting/PrettyReportCallbacksTests.cs
git commit -m "feat: add HtmlReportWriter, a self-contained HTML report with inlined attachments"
```

---

### Task 9: `CucumberMessagesReportWriter`

**Files:**
- Create: `Editor/Reporting/CucumberMessagesReportWriter.cs`
- Modify: `Editor/Reporting/PrettyReportCallbacks.cs` (`RunFinished`, one more `WriteToFile` call)
- Test: `Tests/Editor/Reporting/CucumberMessagesReportWriterTests.cs` (new)
- Test: `Tests/Editor/Reporting/PrettyReportCallbacksTests.cs`
- Create: `docs/adr/0031-report-formats.md`

**Interfaces:**
- Consumes: `PickleScenarioResult`/`PickleStepResult`, `ReportAccumulator.Drain()` (same as Task 8).
- Produces: `public static class CucumberMessagesReportWriter { public static string Format(IReadOnlyList<PickleScenarioResult> results); public static void WriteToFile(IReadOnlyList<PickleScenarioResult> results, string filePath); }`.

- [ ] **Step 1: Write the failing tests**

`Tests/Editor/Reporting/CucumberMessagesReportWriterTests.cs` (new file):

```csharp
using System.Collections.Generic;
using System.Linq;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class CucumberMessagesReportWriterTests
    {
        [Test]
        public void Format_EmitsOneJsonObjectPerLine_CoveringRunAndStepEnvelopes()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult> { new("a step", PickleStepStatus.Passed, null) }
            };

            var lines = CucumberMessagesReportWriter.Format(new[] { result })
                .Split('\n', System.StringSplitOptions.RemoveEmptyEntries);

            Assert.IsTrue(lines.Length >= 5); // testRunStarted, testCase, testCaseStarted, testStepFinished, testCaseFinished, testRunFinished
            Assert.IsTrue(lines.All(l => l.TrimStart().StartsWith("{")));
            StringAssert.Contains("\"testRunStarted\"", lines[0]);
            StringAssert.Contains("\"testRunFinished\"", lines[^1]);
        }

        [Test]
        public void Format_AnUndefinedStep_MapsToTheUndefinedStatus()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult> { new("a step", PickleStepStatus.Undefined, "no step definition found") }
            };

            StringAssert.Contains("UNDEFINED", CucumberMessagesReportWriter.Format(new[] { result }));
        }

        [Test]
        public void Format_AScenarioWithNoStepsAndNoAttachments_StillProducesValidOutput()
        {
            var result = new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() };
            Assert.DoesNotThrow(() => CucumberMessagesReportWriter.Format(new[] { result }));
        }

        [Test]
        public void Format_AStepWithAnAttachment_EmitsAnAttachmentMessage_WithItsBase64Body()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "cm-writer-test.txt");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null, new[] { new PickleAttachment("note", "text/plain", path) }),
                }
            };

            StringAssert.Contains("\"attachment\"", CucumberMessagesReportWriter.Format(new[] { result }));
        }
    }
}
```

Add to `PrettyReportCallbacksTests.cs`:

```csharp
[Test]
public void RunFinished_AlsoWritesTheCucumberMessagesReport()
{
    new PrettyReportCallbacks.Callbacks().RunFinished(null);
    var ndjsonPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-report.ndjson"));
    Assert.IsTrue(File.Exists(ndjsonPath));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "CucumberMessagesReportWriterTests|RunFinished_AlsoWritesTheCucumberMessagesReport"`
Expected: FAIL to compile (`CucumberMessagesReportWriter` doesn't exist yet).

- [ ] **Step 3: Implement `CucumberMessagesReportWriter` and wire it into `RunFinished`**

`Editor/Reporting/CucumberMessagesReportWriter.cs`, same `Format`/`WriteToFile` shape. For each `PickleScenarioResult`: emit one `testCase`/`testCaseStarted` pair, one `testStepFinished` per `PickleStepResult` (its `testStepResult.status` upper-cased from `PickleStepStatus` - `PASSED`/`FAILED`/`SKIPPED`/`UNDEFINED`), one `attachment` message per `PickleAttachment` on either the step or the scenario (base64 body via `Convert.ToBase64String(File.ReadAllBytes(attachment.Path))`, `mediaType` from `PickleAttachment.MediaType`), one `testCaseFinished`. Wrap the whole result set in one `testRunStarted` (first line) and one `testRunFinished` (last line). Use `System.Text.Json`/Unity's bundled JSON utility (`JsonUtility`, or hand-built strings if neither fits NDJSON's one-line-per-message shape cleanly - builder's call, matching whatever the rest of `Editor/Reporting` already uses for anything JSON-shaped, if anything does).

Add the third fixed path (`Logs/pickle-report.ndjson`) and `WriteToFile` call to `PrettyReportCallbacks.RunFinished`, alongside the other two (still one `Drain()` call feeding all three writers).

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors, then the full `Tests/Editor/Reporting` suite with no filter.
Expected: PASS on all.

- [ ] **Step 5: Write ADR 0031**

`docs/adr/0031-report-formats.md`, summarizing both writers (HTML and Cucumber Messages), the "best-effort subset, not full fidelity" scope decision, and the shared `ReportAccumulator.Drain()` wiring, referencing the design doc.

- [ ] **Step 6: Commit**

```bash
git add Editor/Reporting/CucumberMessagesReportWriter.cs Editor/Reporting/PrettyReportCallbacks.cs \
        Tests/Editor/Reporting/CucumberMessagesReportWriterTests.cs Tests/Editor/Reporting/PrettyReportCallbacksTests.cs \
        docs/adr/0031-report-formats.md
git commit -m "feat: add CucumberMessagesReportWriter, an NDJSON Cucumber Messages subset"
```
