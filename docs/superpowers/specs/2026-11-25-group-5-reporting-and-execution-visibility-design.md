---
title: Group 5 - reporting and execution visibility (gap analysis)
date: 2026-11-25
reporter: Ruben Hamers
status: design
---

# Group 5 - reporting and execution visibility

## Intent and why

Four `group-5-reporting-and-execution-visibility` board cards, all found during the same
Cucumber/Reqnroll gap analysis (2026-11-24) that produced group-4, bundled into one plan/PR at
the reporter's request, the same way group-2 and group-4 were:

- `report-pending-skipped-and-undefined-step-statuses`
- `add-a-dry-run-mode`
- `add-html-and-cucumber-messages-report-formats`
- `support-attachments-in-failure-reports`

`report-pending-skipped-and-undefined-step-statuses` is foundational: both
`add-a-dry-run-mode` and `add-html-and-cucumber-messages-report-formats` declare
`depends-on` it - a dry-run report and the new formats both need richer-than-pass/fail
statuses to render anything meaningful. `support-attachments-in-failure-reports` depends on
`expose-scenario-context-to-hooks`, already shipped in group-4.

Each card's own "Open Questions" left a product decision unresolved. Those were settled
directly with the reporter rather than guessed:

- **Dry-run trigger:** both a menu command and a CI-callable static method, sharing one
  orchestration method.
- **Report formats:** build both HTML and Cucumber Messages, not just the higher-value one the
  card itself flagged.
- **Pending status:** Cucumber's "pending" (a step definition exists but is deliberately marked
  not-yet-implemented) has no equivalent authoring mechanism in Pickle today, and the reporter
  chose not to add one in this pass - only `Passed`/`Failed`/`Skipped`/`Undefined` are real
  statuses here.
- **Attachments:** a throwaway spike (see Decisions) found that NUnit's
  `TestContext.AddTestAttachment` does not exist anywhere in Unity's bundled NUnit fork, on
  either editor tested (2022.3.16f1/Mono, 7000.0.0a12/CoreCLR) - confirmed by a compile error
  and a `strings` search of both `nunit.framework.dll` binaries turning up zero "attachment"
  references. This card is therefore new attachment infrastructure, not the thin wrapper the
  card hoped for. The reporter chose to write attachment files to disk immediately
  (`Logs/pickle-attachments/...`) rather than buffer bytes in memory for the run - scenario test
  names are already unique within a run, so there is no collision risk to design around.

## Goals

- **Step statuses.** A `PickleStepStatus` enum (`Passed`, `Failed`, `Skipped`, `Undefined`)
  added to `PickleStepResult` alongside its existing `Passed` bool (kept, derived, for every
  existing consumer). A step after a failing step in the same scenario - today silently missing
  from `stepResults` entirely - gets a synthetic `Skipped` entry. An unmatched step
  (`PickleMissingStepException` specifically - not Ambiguous/Disabled/Invalid, which stay
  `Failed`) gets `Undefined` instead of `Failed`, at the exact existing catch site in
  `ScenarioRunner.Run`. No pending marker, no fifth status.
- **Dry-run mode.** A new, standalone orchestration pass - walk every test assembly's discovered
  `.feature` files/scenarios/steps (the exact same `FeatureFileLocator`/`GherkinDocumentLoader`/
  `ScenarioStepListBuilder` primitives `GherkinSuiteAttribute.BuildFrom` already uses for
  discovery) and call `StepRegistry.Match` on each step, with zero scenario execution, zero
  hooks, zero NUnit `TestMethod` construction. Exposed as one public static method and a
  `Tools/HamerSoft/Pickle/...` menu item that calls it.
- **Report formats.** Two new writers in `Editor/Reporting`, each a second consumer of the exact
  same `ReportAccumulator.Drain()` snapshot `PrettyReportWriter` already consumes: a
  self-contained HTML report (attachments inlined as base64) and a Cucumber Messages (NDJSON)
  writer covering the message types needed to render a readable report in existing Cucumber
  tooling, not full protocol parity.
- **Attachments.** `Attach(byte[] data, string mediaType, string name = null)` plus a path-based
  convenience overload, on both `IStepContext` (recorded against the current step) and
  `IScenarioContext` (recorded against the scenario as a whole, for hook-level captures like a
  failure screenshot from `[AfterScenario]`). Written immediately to
  `<project>/Logs/pickle-attachments/<scenario>/...`; every report format references the stored
  path.

## Non-goals

- A pending-step marker API (the reporter's explicit choice - see Intent).
- Full Cucumber Messages protocol fidelity (hooks, parameter types, undefined-parameter
  messages, etc.) - a best-effort subset sufficient for common consumers (a living-doc viewer)
  is the target; exact scope left to the builder (see What's left to the builder).
- Distinguishing ambiguous/disabled/invalid-step-definition failures as their own status - they
  stay `Failed`, matching the card's own "unbound step" framing rather than Cucumber's broader
  status vocabulary.
- In-memory attachment buffering across the run - considered and rejected (see Approaches).
- Any change to how NUnit/Unity's own Test Runner window displays a scenario's pass/fail -
  richer statuses only ever appear in `pickle-report.txt`/the new formats, exactly like today's
  pass/fail (ADR 0003: one NUnit `TestMethod` per scenario, not per step).

## Approaches considered

1. **Step status representation: a new enum alongside the existing `Passed` bool (chosen) vs.
   replacing `Passed` outright vs. a separate `IsUndefined`/`IsSkipped` bool pair.** An additive
   enum, with `Passed` kept as a derived convenience property - every existing consumer of
   `PickleStepResult.Passed` (the ✔/✘ symbol logic in `PrettyReportWriter`,
   `PickleScenarioResult.Passed`) is untouched. Replacing `Passed` outright would ripple through
   every existing call site for no behavioral gain over an additive property. Two more bools was
   rejected: it doesn't scale if a status is ever added later, and Cucumber's own model is a
   single enum, not independent flags.
2. **Dry-run: new orchestration reusing existing discovery primitives (chosen) vs. extending
   `GherkinSuiteAttribute.BuildFeatureSuite` itself to run matching during every discovery
   pass.** A separate, on-demand pass - running a full matching pass during every real test
   discovery (which already happens once per domain reload) would silently change today's
   behavior (a malformed/unbound step currently only fails when its scenario actually runs) and
   isn't what either entry point (menu item, CI script) actually wants - an explicit, standalone
   check, not a side effect of discovery.
3. **Report formats: both HTML and Cucumber Messages as parallel `ReportAccumulator.Drain()`
   consumers (chosen, the reporter's explicit choice) vs. one now, one later.** Both now. No
   pipeline change either way - `PrettyReportCallbacks.RunFinished` already calls `Drain()` once;
   each new writer is one more `XWriter.WriteToFile(results, path)` call reading the same
   already-drained list, so building both together costs no more architecturally than building
   one at a time.
4. **Attachments: write to disk immediately inside `Attach()` (chosen, the reporter's explicit
   choice, after a first pass recommended the opposite) vs. buffer raw bytes in memory until a
   writer runs.** Disk-immediate - simpler, and the original "collision" concern (raised, then
   dropped) doesn't hold: `GherkinSuiteAttribute.BuildFeatureSuite` already deduplicates every
   scenario's test name within a run (`UniqueName`), so a per-scenario folder keyed on that name
   can't collide within one run. A later run overwrites the same folder, exactly like
   `pickle-report.txt` itself is already overwritten each run - no history is kept today, and
   this doesn't change that.
5. **Attachment call-site split: `IStepContext.Attach` -> the current step's `PickleStepResult`;
   `IScenarioContext.Attach` -> the whole `PickleScenarioResult` (chosen) vs. everything landing
   on the scenario only.** Split by context: a step-level screenshot (e.g. "Then I should see
   the game-over screen") belongs next to that specific step in the report, while a hook-level
   capture (e.g. `[AfterScenario]` deciding to screenshot only on failure, using
   `IScenarioContext.Passed`) has no "current step" to attach to at that point.

## Decisions

### Step statuses (`Editor/Reporting/PickleStepResult.cs`, `Editor/Execution/ScenarioRunner.cs`)

```csharp
public enum PickleStepStatus { Passed, Failed, Skipped, Undefined }

public readonly struct PickleStepResult
{
    public PickleStepResult(string stepText, PickleStepStatus status, string failureMessage,
        IReadOnlyList<PickleAttachment> attachments = null) { ... }

    public string StepText { get; }
    public PickleStepStatus Status { get; }
    /// Derived, unchanged in meaning: true only when Status == Passed.
    public bool Passed => Status == PickleStepStatus.Passed;
    public string FailureMessage { get; }
    public IReadOnlyList<PickleAttachment> Attachments { get; }
}
```

- Every existing `new PickleStepResult(text, bool, message)` call site (sixteen, all synthetic
  hook-failure/abandoned-scenario entries) migrates to pass `PickleStepStatus.Failed` literally
  in place of the bool it passed before - none of them ever passed `true` (they are, by
  construction, failure-reporting call sites), so this is a mechanical swap with no behavior
  change.
- At the real per-step call site (`ScenarioRunner.cs:538`), the status is computed as:
  ```csharp
  var status = stepOutcomeFailure == null ? PickleStepStatus.Passed
      : stepOutcomeFailure is PickleMissingStepException ? PickleStepStatus.Undefined
      : PickleStepStatus.Failed;
  stepResults.Add(new PickleStepResult(step.Text, status, stepOutcomeFailure?.Message, stepContext.Attachments));
  ```
  `PickleAmbiguousStepException`/`PickleDisabledStepException`/`PickleInvalidStepDefinitionException`
  all fall through to `Failed`, unchanged from today (see Non-goals).
- The step loop (`ScenarioRunner.cs:471-567`) changes from `foreach (var step in
  scenarioCase.Steps)` to an indexed loop so a `break` on failure can still enumerate the
  remaining, never-run steps and record each as
  `new PickleStepResult(skipped.Text, PickleStepStatus.Skipped, null)` - closing the gap where
  they are silently absent today.

### Dry-run mode (`Editor/Execution/PickleDryRun.cs`, new)

```csharp
public static class PickleDryRun
{
    /// Checked by a known test assembly - exposed for tests and for a caller that already has
    /// one Assembly in hand. Never called with an Assembly from a CI command line (see RunAll).
    public static PickleDryRunReport Run(Assembly testAssembly);

    /// Discovers every loaded assembly carrying a [GherkinSuite] marker type and aggregates
    /// Run(testAssembly) across all of them into one report. The single entry point both the
    /// Tools menu item and a CI script's -executeMethod call use - Unity's -executeMethod has no
    /// way to pass a System.Reflection.Assembly from the command line, so the CI-facing method
    /// must be parameterless.
    public static PickleDryRunReport RunAll();
}

public readonly struct PickleDryRunReport
{
    public bool Success { get; }
    public IReadOnlyList<PickleDryRunFailure> Failures { get; }
}

public readonly struct PickleDryRunFailure
{
    public string FeatureName { get; }
    /// Null for a feature-level failure (the .feature file itself failed to parse) - see below.
    public string ScenarioName { get; }
    public string StepText { get; }
    /// The exception Match() threw (PickleMissingStepException - carrying a generated snippet,
    /// same as a real run - Ambiguous, Disabled, or Invalid), or the PickleParseException for a
    /// feature-level failure.
    public Exception Exception { get; }
}
```

- `GherkinSuiteAttribute.For(Assembly)` (currently `private`, `Editor/Execution/GherkinSuiteAttribute.cs:310`)
  widens to `internal` (assembly-scoped, not a public API change) so `PickleDryRun.Run` resolves
  its `StepRegistry` through it rather than duplicating its setup. This matters: production's
  real setup scans `StepAssembliesFor(testAssembly)` - the test assembly **plus Pickle's own
  built-in-steps assembly** (`EventuallySteps.Assembly`) - and pre-scans every `[ParameterType]`
  definition across both into `StepPatternCompiler` *before* any step scanning, both filtered by
  `IsNotIgnored`. An independent, minimal `new StepRegistry(); registry.ScanAssembly(testAssembly);`
  (an earlier draft of this design) would misreport a built-in step (e.g. `Eventually ...`) as
  `Undefined` and would race custom `[ParameterType]` patterns if dry-run is the first thing in
  the process to touch them - exactly the primary CI use case (validating feature files before
  any real test run). Reusing `For` directly - rather than mirroring its sequence by hand -
  means there's nothing for dry-run's setup to drift out of sync with. This also means a dry run
  immediately before or after a real test run costs nothing extra: same cache, same instance.
  `Run(testAssembly)` then walks `FeatureFileLocator.FindFeatureFiles(testAssembly)` ->
  `GherkinDocumentLoader.Load` -> `feature.Scenarios` -> `ScenarioStepListBuilder.Build(feature,
  scenario)` -> every case's `Steps`, calling that resolved registry's `.Match(step.Text)` for
  each - the same four exception types a real run already catches, including setting `.Snippet`
  on a `PickleMissingStepException` via the same `MissingStepSnippetGenerator.Generate` call
  `ScenarioRunner` already makes. Never executes a step, never resolves a container, never
  touches hooks.
- A `.feature` file that fails to parse is caught per-file exactly where `GherkinSuiteAttribute.BuildFrom`
  already catches `PickleParseException` for the same reason (one malformed file must not abort
  the whole pass) - recorded as `new PickleDryRunFailure(Path.GetFileNameWithoutExtension(path),
  null, null, e)` and the loop moves to the next file. `ScenarioStepListBuilder.Build` itself
  never throws (scenario-outline placeholder mismatches fall back to literal text, per that
  card's own earlier precedent), so no equivalent per-scenario catch is needed.
- `RunAll()` enumerates `AppDomain.CurrentDomain.GetAssemblies()`, skipping dynamic assemblies and
  any whose `GetTypes()` throws `ReflectionTypeLoadException` (a handful of Editor-context
  assemblies can't always be reflected over cleanly), keeping only those containing a type
  carrying `[GherkinSuite]`, and aggregates `Run` across each into one combined
  `PickleDryRunReport`.
- `[MenuItem("Tools/HamerSoft/Pickle/Dry Run")]` (new, alongside the existing Feature File
  Browser item at the same menu root) calls `PickleDryRun.RunAll()` and prints a summary
  (pass/fail count, each failure's feature/scenario/step and message) to the Console - matching
  the project's existing `Debug.LogError`-for-visibility precedent rather than opening a new
  window.
- `RunAll()` is also the method a CI script calls via `-executeMethod` in batch mode; it returns
  a result rather than calling `EditorApplication.Exit` itself, leaving the CI script's own
  wrapper to decide the process exit code - keeping `PickleDryRun` decoupled from any one CI
  convention.

### Report formats (`Editor/Reporting/HtmlReportWriter.cs`, `Editor/Reporting/CucumberMessagesReportWriter.cs`, both new)

- Both follow `PrettyReportWriter`'s exact existing shape - a static
  `Format`/`WriteToFile(IReadOnlyList<PickleScenarioResult>, string path)` - and are called from
  `PrettyReportCallbacks.Callbacks.RunFinished` alongside the existing call, writing to
  `Logs/pickle-report.html`/`Logs/pickle-report.ndjson` respectively. `ReportAccumulator.Drain()`
  is called once (unchanged) and its result handed to all three writers.
- **HTML:** one self-contained file, no external CSS/JS/image references - every attachment is
  embedded as a base64 `data:` URI (`<img>` for an image mediaType, a download link for anything
  else); color-coded by the new `PickleStepStatus` (green/red/grey/amber for
  passed/failed/skipped/undefined).
- **Cucumber Messages:** NDJSON, one JSON object per line, covering `testRunStarted`/`testCase`/
  `testCaseStarted`/`testStepFinished`/`attachment`/`testCaseFinished`/`testRunFinished`
  envelopes - the subset a living-doc viewer needs to render a readable report. Each
  `testStepFinished`'s `testStepResult.status` maps directly from `PickleStepStatus`. An `Attach`
  call becomes one `attachment` message with a base64 `body`, read back off disk (already
  written by `AttachmentStore`) at write time. Exact fidelity to the full protocol is explicitly
  out of scope (see Non-goals).

### Attachments (`Editor/Execution/ScenarioRunner.cs`, `Editor/Reporting/PickleAttachment.cs` new, `Editor/Reporting/AttachmentStore.cs` new)

```csharp
public readonly struct PickleAttachment
{
    public string Name { get; }
    public string MediaType { get; }
    /// Absolute path under <project>/Logs/pickle-attachments/..., already written by the time
    /// this exists.
    public string Path { get; }
}
```

```csharp
public interface IStepContext
{
    // ...existing members unchanged...
    void Attach(byte[] data, string mediaType, string name = null);
    void Attach(string filePath, string name = null);
}

public interface IScenarioContext
{
    // ...existing members unchanged...
    void Attach(byte[] data, string mediaType, string name = null);
    void Attach(string filePath, string name = null);
}
```

- `AttachmentStore.Save(string scenarioTestName, byte[] data, string mediaType, string name, int
  index)` (internal) sanitizes `scenarioTestName`/`name` (strip
  `Path.GetInvalidFileNameChars()`, replace with `_` - new, small helper; no existing precedent
  in the codebase to reuse) and writes to
  `<project>/Logs/pickle-attachments/<sanitized scenario name>/<index:000>-<sanitized name or
  "attachment">.<ext>`, with `ext` from a small static `mediaType -> extension` lookup
  (`image/png`->`.png`, `image/jpeg`->`.jpg`, `text/plain`->`.txt`, default `.bin`). The
  path-based `Attach` overload reads the file's bytes and infers `mediaType` from its own
  extension (the inverse lookup), then calls through the byte-based primitive - every attachment
  ends up under Pickle's own folder regardless of which overload was used.
- `PickleStepContext` (concrete `IStepContext`) and `PickleScenarioContext` (concrete
  `IScenarioContext`) each grow a mutable `List<PickleAttachment>` (`Attachments`), appended to
  by their own `Attach()`, and an incrementing counter passed as `AttachmentStore.Save`'s
  `index`.
- `PickleStepContext.Attachments` is cleared at the same point `stepContext.Step`/`.Passed`/
  `.Failure` are already reset per-step (`ScenarioRunner.cs:478-480`), so a `[BeforeStep]`/
  `[AfterStep]` hook's `Attach` call (sharing the same `stepContext` instance as the step itself,
  per ADR 0016) lands on that same step's `PickleStepResult.Attachments` - no special-casing
  needed.
- `PickleScenarioContext.Attachments` is never cleared mid-scenario (one scenario, one
  `PickleScenarioResult`); it's read into `PickleScenarioResult.Attachments` (a new settable
  property - mutable class, no struct-immutability constraint to work around) at each of the
  three existing `new PickleScenarioResult { ... }` call sites (`ScenarioRunner.cs:280`, `324`,
  `744`).

## What's left to the builder

- Exact Cucumber Messages envelope subset and field-level mapping beyond the shape sketched
  above - the plan should follow the one-ADR-per-sub-feature granularity ADRs 0014-0019/0024-0027
  already established (next available number: **0028**); whether the two new report formats
  share one ADR or get one each is also left open, mirroring how group-4's own design doc left
  its ADR-count question to the plan.
- Precise wording of the dry-run Console summary output format (pass/fail counts, per-failure
  line shape).
- Whether `AttachmentStore`'s mediaType<->extension lookup needs more entries than the four
  sketched above before the builder judges it "enough" for common Unity screenshot/log use (PNG,
  JPEG, plain text) - more can be added without any interface change.
- Converting `ScenarioRunner.Run`'s step loop from `foreach` to an indexed loop (for the
  Skipped-entries work) touches a block that already carries several other recent features
  (`Order`, `Expression`, `IScenarioContext`, the step loop itself) - the plan should isolate
  this as its own task with its own focused test, not bundle it into the status-enum task's diff.
