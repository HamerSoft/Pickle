# Pickle Coverage Skill + Dry-Run CliCommand Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An agent on a consumer project reaches for Pickle BDD coverage by default when it
changes behavior (unprompted, like it already does for unit tests), and can check/run that
coverage from a terminal-only session — fast via an optional `com.unity.pipeline` CliCommand,
always via `unity test --filter`.

**Architecture:** Two independent halves. (1) Content: a new `pickle-coverage` skill plus a
short directive line in the scaffolded `AGENTS.md` section drive the "write it by default"
behavior; `AgentDocsScaffolder` is generalized to ship any number of skill folders instead of
one hardcoded one. (2) Code: a `pickle_dry_run` `[CliCommand]`, wrapping the existing
`PickleDryRun.RunAll()`, lives in a new satellite Editor asmdef gated by `versionDefines`/
`defineConstraints` so it only compiles when `com.unity.pipeline` is installed — gated only on a
`versionDefines`-generated `PICKLE_PIPELINE` symbol plus `includePlatforms: ["Editor"]`, **not**
`UNITY_INCLUDE_TESTS` (see the Global Constraints note below — that symbol turned out to be
broken for exactly this package's real consumers). CI's pinned Unity version moves
to `6000.4.11f1` (a Unity 6.x build already installed locally) so that package can actually be
tested at all (`com.unity.pipeline` requires Unity 6.0+). GitHub Actions CI credits are exhausted
for this round, so every verification step in this plan that would normally "push and watch
Actions" instead runs locally against that installed editor; the CI YAML itself is still written
and committed, just not re-verified in Actions until credits return.

**Tech Stack:** C#/Unity Editor APIs, NUnit (Unity Test Framework), Unity Package Manager asmdef
gating (`versionDefines`/`defineConstraints`), GitHub Actions + `game-ci/unity-test-runner@v4`.

**Spec:** `docs/superpowers/specs/2026-12-05-pickle-coverage-skill-and-dry-run-clicommand-design.md`

## Global Constraints

- Never add a reference to `Unity.Pipeline`/`Unity.Pipeline.Commands` (from `com.unity.pipeline`)
  anywhere that compiles unconditionally — a consumer project may not have that package.
- `[CliCommand]`/`[CliArg]` are compile-time attributes (assembly `Unity.Pipeline`, namespace
  `Unity.Pipeline.Commands`) — no reflection-only substitute exists.
- `com.unity.pipeline` requires **Unity 6.0+** (confirmed in the `unity-cli` skill's own docs).
  Nothing that depends on it can be tested against Pickle's current CI pin, Unity `2022.3.16f1`.
- New optional-package gating uses `versionDefines` (to generate a `PICKLE_PIPELINE` symbol) +
  `defineConstraints: ["PICKLE_PIPELINE"]` + `includePlatforms: ["Editor"]`. **Do not** add
  `UNITY_INCLUDE_TESTS` to this or any new asmdef: a same-session bug fix (commit `1daf795`,
  pre-dating this plan's execution) found that symbol is only ever set for an **embedded**
  package, never for a real consumer's `file:`/git/registry install — it was removed from
  `Editor/com.hamersoft.pickle.Editor.asmdef` and two others for exactly that reason. Using it
  on the new satellite asmdef would silently break `pickle_dry_run` for every real consumer,
  the same way the whole package was broken before that fix.
- Every new cross-asmdef reference introduced by this plan uses the **assembly name string**
  (e.g. `"com.hamersoft.pickle.Editor"`, `"Unity.Pipeline"`), never a `"GUID:..."` entry — a new
  asmdef's own GUID doesn't exist until Unity imports it, and this plan's author/implementer
  cannot invent one. (Unity's own `com.unity.pipeline` package itself references assemblies this
  way, e.g. `Unity.Pipeline.Editor.asmdef`'s `"references": ["Unity.Pipeline", ...]` — this is a
  normal, supported form, not a workaround.)
- **Never hand-author a `.meta` file.** Every new file in this plan (asmdefs, `.cs`, `.md`) gets
  its `.meta` from Unity's own `AssetDatabase` on next Editor open/import (a CLI test run counts)
  — do not create one, and do not list creating one as a step.
- `unity command <name>` needs a **reachable, already-running** Editor with a live Pipeline
  server — the package being installed is necessary but not sufficient; calling it against a
  cold/no-Editor project can hang.

## Review Focus

- A consumer project **without** `com.unity.pipeline` installed must see zero compile impact
  from the new satellite asmdef — exercised by every task's own CI run from Task 1 onward, since
  the main (no-Pipeline) job keeps compiling the whole package on every change; no dedicated test
  needed beyond that already-continuous check.
- Extracting `DryRunMenu`'s inline logging into a shared formatter must not change what an
  existing user sees in the Console — Task 2 pins the exact current strings in tests before
  `DryRunMenu` is touched.
- `pickle_dry_run`'s return value must faithfully reflect `PickleDryRun.RunAll()` — not a
  re-implementation that can silently drift from it — Task 5's wiring test asserts the command's
  output equals the formatter applied to a fresh `RunAll()` call directly.
- Generalizing the scaffolder must still produce **exactly one** folder per skill
  (`.claude/skills/pickle-bdd/` and `.claude/skills/pickle-coverage/`), never merging or dropping
  either — Task 3's updated integration test loops every subfolder of the real template root, so
  Task 4 adding the second real skill folder extends that same test's coverage for free.
- A consumer whose `AGENTS.md` already has a pre-existing (older) Pickle section must still be
  replaced cleanly on the next scaffold run, not duplicated — already covered by the existing
  `WriteAgentsSection_RunTwice_DoesNotDuplicateBlock` / `ScaffoldInto_RunTwice_LeavesExactlyOneBlock`
  tests, which operate on the whole block regardless of its text, so the new directive line
  doesn't need new tests for this.

---

### Task 1: Bump CI's pinned Unity version to 6000.4.11f1

**Files:**
- Modify: `.github/workflows/test.yml`

**Interfaces:** None (CI config only, no code).

- [ ] **Step 1: Change the pinned version**

  In `.github/workflows/test.yml`, change `env.UNITY_VERSION` from `2022.3.16f1` to `6000.4.11f1`
  — the Unity 6.x build installed locally at `/home/plcbo/Unity/Hub/Editor/6000.4.11f1`, chosen
  over a nominal LTS patch specifically so this task's own verification (next step) is actually
  runnable right now. Touch nothing else in the file for this task.

- [ ] **Step 2: Verify locally (no GitHub CI credits this round)**

  Run the existing suite locally against the newly-installed version, both modes, mirroring
  ADR 0001's dual-runtime convention:

  ```
  unity test /home/plcbo/Projects/Unity/Pickle --editor-version 6000.4.11f1 --mode EditMode
  unity test /home/plcbo/Projects/Unity/Pickle --editor-version 6000.4.11f1 --mode PlayMode
  ```

  Expected: both green, exactly as at `2022.3.16f1`. If something in the existing suite breaks
  only at 6.x (an API that moved/was removed), fix it here, before any other task — don't let a
  Unity-version-bump regression get tangled up with new Pipeline code in review. Once GitHub CI
  credits are available again, re-run this same check by pushing and watching the `test-package`
  matrix and `test-sample` job in Actions — that hasn't happened yet for this change.

  Note: this does not change `package.json`'s declared `"unity": "2021.3"` minimum-supported
  version for consumers — only what CI/local verification tests against. That's an accepted side
  effect of this task, not something to fix here.

- [ ] **Step 3: Commit**

```bash
git add .github/workflows/test.yml
git commit -m "ci: bump pinned Unity version to 6000.4.11f1 so com.unity.pipeline can be tested"
```

---

### Task 2: Extract a shared, testable dry-run report formatter

**Files:**
- Create: `Editor/Execution/PickleDryRunReportFormatter.cs`
- Modify: `Editor/Tooling/DryRunMenu.cs`
- Test: `Tests/Editor/Execution/PickleDryRunReportFormatterTests.cs`

**Interfaces:**
- Consumes: `PickleDryRunReport`, `PickleDryRunFailure` (both in `HamerSoft.Pickle.Editor.Execution`,
  already defined in `Editor/Execution/PickleDryRun.cs`).
- Produces (for Task 5): `HamerSoft.Pickle.Editor.Execution.PickleDryRunReportFormatter` with
  `public const string SuccessMessage`, `public static string FormatFailure(PickleDryRunFailure failure)`,
  `public static string FormatReport(PickleDryRunReport report)`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void FormatFailure_ParseFailure_ScenarioNameNull_FormatsAsFailedToParse()
{
    var failure = new PickleDryRunFailure("F", null, null, new Exception("boom"));
    Assert.AreEqual("Pickle dry run: F failed to parse - boom", PickleDryRunReportFormatter.FormatFailure(failure));
}

[Test]
public void FormatFailure_StepFailure_FormatsFeatureScenarioStepAndMessage()
{
    var failure = new PickleDryRunFailure("F", "S", "a step", new Exception("boom"));
    Assert.AreEqual("Pickle dry run: F / S / \"a step\" - boom", PickleDryRunReportFormatter.FormatFailure(failure));
}

[Test]
public void FormatReport_Success_ReturnsSuccessMessage()
{
    var report = new PickleDryRunReport(true, new List<PickleDryRunFailure>());
    Assert.AreEqual(PickleDryRunReportFormatter.SuccessMessage, PickleDryRunReportFormatter.FormatReport(report));
}

[Test]
public void FormatReport_WithFailures_JoinsFormattedFailureLines()
{
    var failures = new List<PickleDryRunFailure> { new("F", "S", "a step", new Exception("boom")) };
    var report = new PickleDryRunReport(false, failures);
    Assert.AreEqual(PickleDryRunReportFormatter.FormatFailure(failures[0]), PickleDryRunReportFormatter.FormatReport(report));
}
```

- [ ] **Step 2: Run tests to verify they fail**

  Run via Unity's Test Runner (EditMode) or
  `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 6000.4.11f1 --mode EditMode --filter "PickleDryRunReportFormatterTests"`.
  Expected: FAIL — `PickleDryRunReportFormatter` does not exist yet.

- [ ] **Step 3: Implement `PickleDryRunReportFormatter` in `Editor/Execution/PickleDryRunReportFormatter.cs`**

  `SuccessMessage` and the `FormatFailure` ternary are a byte-for-byte copy of `DryRunMenu`'s
  current inline strings (`"Pickle dry run: every step resolves to a binding."` and the two-branch
  ternary already in `DryRunMenu.RunDryRunFromMenu`). `FormatReport` is
  `report.Success ? SuccessMessage : string.Join("\n", report.Failures.Select(FormatFailure))`.

- [ ] **Step 4: Run tests to verify they pass**

  Same command as Step 2. Expected: PASS.

- [ ] **Step 5: Point `DryRunMenu` at the shared formatter**

  Replace `DryRunMenu.RunDryRunFromMenu`'s inline `Debug.Log`/`Debug.LogError` strings with calls
  to `PickleDryRunReportFormatter.SuccessMessage` and `PickleDryRunReportFormatter.FormatFailure(f)`
  respectively — same `Debug.Log` on success, same per-failure `Debug.LogError` loop, now sourcing
  their text from the shared formatter instead of inlining it.

- [ ] **Step 6: Commit**

```bash
git add Editor/Execution/PickleDryRunReportFormatter.cs Editor/Tooling/DryRunMenu.cs Tests/Editor/Execution/PickleDryRunReportFormatterTests.cs
git commit -m "refactor: extract a shared, testable dry-run report formatter from DryRunMenu"
```

---

### Task 3: Generalize `AgentDocsScaffolder` to ship any number of skill folders

**Files:**
- Modify: `Editor/Tooling/AgentDocsScaffolder.cs`
- Modify: `Tests/Editor/Tooling/AgentDocsScaffolderTests.cs`

**Interfaces:**
- Produces (for Task 4 and any future skill): `AgentDocsScaffolder.ResolveSkillTemplatesRoot(): string`
  (replaces the old `ResolveSkillTemplateSourceDir()` — returns the `ClaudeSkillTemplate~` directory
  itself, not one specific skill's subfolder). `ScaffoldInto(string projectRoot)` keeps its existing
  signature.

- [ ] **Step 1: Update the tests for the new shape, and watch them fail**

  In `AgentDocsScaffolderTests.cs`:
  - Replace `ResolveSkillTemplateSourceDir_ReturnsADirectoryContainingSkillMd` with
    `ResolveSkillTemplatesRoot_ReturnsADirectoryContainingAPickleBddSubfolderWithSkillMd`, asserting
    `Directory.Exists(Path.Combine(root, "pickle-bdd"))` and
    `File.Exists(Path.Combine(root, "pickle-bdd", "SKILL.md"))`.
  - Rewrite `ScaffoldInto_WritesAgentsMdAndAllSkillFiles` to loop over
    `Directory.GetDirectories(AgentDocsScaffolder.ResolveSkillTemplatesRoot())` and, for each
    `skillDir`, assert every file under it exists at
    `Path.Combine(m_TempDir, ".claude", "skills", Path.GetFileName(skillDir), <relative path>)`
    (reuse `AgentDocsWriter.GetRelativePathWithForwardSlashes` exactly as the original test did).
  - `ScaffoldInto_RunTwice_OverwritesSkillFilesWithCurrentContent` keeps testing `pickle-bdd/SKILL.md`
    specifically — that skill folder still exists post-generalization, no change needed to this test.
  - The two `AGENTS.md`-focused tests (`RunTwice_LeavesExactlyOneBlock`,
    `AmbiguousExistingAgentsMd_ThrowsAndDoesNotModifyIt`) are untouched.

  Run them (same `unity test ... --filter "AgentDocsScaffolderTests"` style as Task 2) — expect
  FAIL: `ResolveSkillTemplatesRoot` doesn't exist yet, old call sites still reference the old name.

- [ ] **Step 2: Implement the generalized `AgentDocsScaffolder`**

  - Rename `ResolveSkillTemplateSourceDir()` to `ResolveSkillTemplatesRoot()`; it returns
    `Path.Combine(packageInfo.resolvedPath, "ClaudeSkillTemplate~")` (drop the `"pickle-bdd"`
    segment) — same `InvalidOperationException` on an unresolved `PackageInfo` as today.
  - In `ScaffoldInto`, after writing `AGENTS.md`, replace the single hardcoded
    `AgentDocsWriter.CopySkillFiles(skillSourceDir, skillRoot)` call with a loop:
    `foreach (var skillDir in Directory.GetDirectories(ResolveSkillTemplatesRoot()))`, copying each
    to `Path.Combine(projectRoot, ".claude", "skills", Path.GetFileName(skillDir))`, logging the same
    `"Pickle: wrote the Claude Code skill to '{skillRoot}'."` message per skill (now one line per
    skill instead of one line total).

- [ ] **Step 3: Run tests to verify they pass**

  Expected: PASS. At this point only `pickle-bdd` exists on disk, so this is "generalized to N,
  verified at N=1" — Task 4 adds the second real folder and this same test covers it without
  further changes.

- [ ] **Step 4: Commit**

```bash
git add Editor/Tooling/AgentDocsScaffolder.cs Tests/Editor/Tooling/AgentDocsScaffolderTests.cs
git commit -m "refactor: generalize AgentDocsScaffolder to ship any number of skill folders"
```

---

### Task 4: Add the `pickle-coverage` skill and the default-coverage directive

**Files:**
- Create: `ClaudeSkillTemplate~/pickle-coverage/SKILL.md`
- Modify: `Editor/Tooling/AgentDocsContent.cs`
- Modify: `Tests/Editor/Tooling/AgentDocsContentTests.cs`

**Interfaces:** None new (content only; ships through Task 3's already-generalized scaffolder).

- [ ] **Step 1: Write the failing content test**

```csharp
[Test]
public void AgentsSectionBody_StatesDefaultCoverageBehavior()
{
    StringAssert.Contains("the same way you'd add a unit test", AgentDocsContent.AgentsSectionBody);
}
```

- [ ] **Step 2: Run it to verify it fails**

  Expected: FAIL — phrase not present yet.

- [ ] **Step 3: Add the directive line to `AgentDocsContent.AgentsSectionBody`**

  Insert, immediately after "...Works on both Mono and CoreCLR." and before the
  "### Writing a scenario" heading:

  > When you add or change gameplay/player-facing behavior, add or update a `.feature` scenario
  > covering it - the same way you'd add a unit test, even if nobody asked for BDD coverage by
  > name.

  Keep it to this one short paragraph — it must read as a default, not a policy document.

- [ ] **Step 4: Run the test to verify it passes, then run `AgentsSectionBody_MentionsCoreTopics` too**

  Expected: both PASS — the new paragraph is additive, so the existing topic-substring assertions
  are unaffected.

- [ ] **Step 5: Write `ClaudeSkillTemplate~/pickle-coverage/SKILL.md`**

```markdown
---
name: pickle-coverage
description: Use when implementing, fixing, or changing any gameplay or player-facing behavior in this Unity project - before finishing, decide whether to add or update a Pickle BDD .feature scenario covering it, the same way you'd add a unit test. Also covers running Pickle scenarios from a terminal-only/headless session with no Unity Editor UI open.
---

# Pickle coverage

Default: when you add or change gameplay/player-facing behavior, add or update a Pickle
`.feature` scenario covering it - the same way you'd add a unit test for new logic - even if
nobody asked for BDD coverage by name. Skip it for changes with no behavior to cover (a typo
fix, a pure refactor, an internal-only helper with no player-visible effect).

See the `pickle-bdd` skill for exact Gherkin/step syntax once you've decided to write one.

## Running headless, with no Editor UI open

1. Probe whether a Unity Editor is already running and reachable: `unity status`. If it reports
   no `ready` instance, skip step 2 - don't attempt it against a cold project, it can hang.
2. If an Editor is reachable and `com.unity.pipeline` is installed, try the fast, warm,
   sub-second check first: `unity command pickle_dry_run`. It catches a typo'd step or missing
   definition before you run anything. If this command itself errors (for example, the Editor is
   in Safe Mode and the Pipeline server isn't up), don't retry it - fall through to step 3.
3. Run the actual scenario(s) the normal way, alongside the rest of the suite:
   `unity test <project> --filter "<ScenarioName>"`. This always works, with or without
   `com.unity.pipeline` - Pickle scenarios are real NUnit tests.
```

- [ ] **Step 6: Re-run `AgentDocsScaffolderTests`**

  Expected: PASS, and now actually exercising two skill folders (`pickle-bdd`, `pickle-coverage`)
  through the loop Task 3 wrote — confirms the new skill ships correctly with no further scaffolder
  changes.

- [ ] **Step 7: Commit**

```bash
git add ClaudeSkillTemplate~/pickle-coverage/SKILL.md Editor/Tooling/AgentDocsContent.cs Tests/Editor/Tooling/AgentDocsContentTests.cs
git commit -m "feat: add pickle-coverage skill and default-coverage directive"
```

---

### Task 5: `pickle_dry_run` CliCommand, gated on `com.unity.pipeline`

**Files:**
- Create: `Editor/Pipeline/com.hamersoft.pickle.Editor.Pipeline.asmdef`
- Create: `Editor/Pipeline/PickleDryRunCommand.cs`
- Create: `Tests/Editor/Pipeline/com.hamersoft.pickle.Tests.Editor.Pipeline.asmdef`
- Test: `Tests/Editor/Pipeline/PickleDryRunCommandTests.cs`

**Interfaces:**
- Consumes: `PickleDryRun.RunAll()` and `PickleDryRunReportFormatter.FormatReport` (Task 2), both
  in `HamerSoft.Pickle.Editor.Execution`, from the main `com.hamersoft.pickle.Editor` asmdef.
- Produces: a `[CliCommand("pickle_dry_run", ...)]`-decorated `HamerSoft.Pickle.Editor.Pipeline.PickleDryRunCommand.Run(): string`.

This whole task only compiles when `com.unity.pipeline` is installed (per the Global Constraints'
`versionDefines`/`defineConstraints` gating) — it cannot be exercised by Pickle's main CI job.
Task 6 is what actually runs these tests.

- [ ] **Step 1: Create the satellite Editor asmdef**

  `Editor/Pipeline/com.hamersoft.pickle.Editor.Pipeline.asmdef`:

```json
{
    "name": "com.hamersoft.pickle.Editor.Pipeline",
    "rootNamespace": "",
    "references": [
        "com.hamersoft.pickle.Editor",
        "Unity.Pipeline"
    ],
    "includePlatforms": ["Editor"],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": false,
    "defineConstraints": ["PICKLE_PIPELINE"],
    "versionDefines": [
        { "name": "com.unity.pipeline", "expression": "0.0.0", "define": "PICKLE_PIPELINE" }
    ],
    "noEngineReferences": false
}
```

- [ ] **Step 2: Write `PickleDryRunCommand`**

```csharp
using HamerSoft.Pickle.Editor.Execution;
using Unity.Pipeline.Commands;

namespace HamerSoft.Pickle.Editor.Pipeline
{
    public static class PickleDryRunCommand
    {
        [CliCommand("pickle_dry_run",
            "Checks every Pickle .feature step resolves to a step definition, without running any scenario",
            MainThreadRequired = true)]
        public static string Run() => PickleDryRunReportFormatter.FormatReport(PickleDryRun.RunAll());
    }
}
```

- [ ] **Step 3: Create the gated test asmdef**

  `Tests/Editor/Pipeline/com.hamersoft.pickle.Tests.Editor.Pipeline.asmdef` — same
  `defineConstraints`/`versionDefines` pair as Step 1, `references: ["com.hamersoft.pickle.Editor", "com.hamersoft.pickle.Editor.Pipeline", "Unity.Pipeline"]`,
  `precompiledReferences: ["nunit.framework.dll"]`, `includePlatforms: ["Editor"]`.

- [ ] **Step 4: Write the failing tests**

```csharp
[Test]
public void Run_ReturnsFormattedReportFromRunAll()
{
    var expected = PickleDryRunReportFormatter.FormatReport(PickleDryRun.RunAll());
    Assert.AreEqual(expected, PickleDryRunCommand.Run());
}

[Test]
public void Run_IsRegisteredAsPickleDryRunCliCommand()
{
    var method = typeof(PickleDryRunCommand).GetMethod(nameof(PickleDryRunCommand.Run));
    var attr = method.GetCustomAttribute<CliCommandAttribute>();
    Assert.IsNotNull(attr);
    Assert.AreEqual("pickle_dry_run", attr.Name);
}
```

  These cannot be run locally without `com.unity.pipeline` installed — proceed to Step 5/6 and
  Task 6 for the actual run.

- [ ] **Step 5: Confirm the no-Pipeline suite still passes locally**

  Run `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 6000.4.11f1 --mode EditMode`
  again (same command as Task 1 Step 2) with these new files present but `com.unity.pipeline`
  **not** installed in this project. Expected: still green — this is the Review Focus check that
  the whole new asmdef is correctly excluded when the package isn't present. Once GitHub CI
  credits are available again, this is also exactly what the `test-package`/`test-sample` jobs
  re-verify in Actions.

- [ ] **Step 6: Commit**

```bash
git add Editor/Pipeline Tests/Editor/Pipeline
git commit -m "feat: add pickle_dry_run CliCommand, gated behind an optional com.unity.pipeline dependency"
```

---

### Task 6: Verify the Pipeline CliCommand for real, and write best-effort CI coverage for later

**Files:**
- Modify: `.github/workflows/test.yml`

**Interfaces:** None (CI config only). This task's real proof is the local run in Step 1, not CI.

GitHub Actions credits are exhausted this round, so this task's actual verification happens
locally against the installed `6000.4.11f1` editor — which, driven live via `unity command`, is
better proof than a CI test-pass line anyway: it's the literal agent workflow this whole card is
for. The CI job (Steps 2–3) is still written and committed so it's ready the moment credits
return, but is **not** re-verified in Actions this round.

- [ ] **Step 1: Verify locally against a live, installed 6000.4.11f1 Editor**

  1. Create a throwaway project in the scratchpad directory and point it at this package and at
     `com.unity.pipeline`:
     ```
     unity projects new pickle-pipeline-check --path /tmp/claude-1000/s/030715254660/scratchpad --editor-version 6000.4.11f1
     ```
  2. Edit that new project's `Packages/manifest.json` (plain JSON, not a Unity asset — fine to
     hand-edit) to add:
     ```json
     "com.hamersoft.pickle": "file:/home/plcbo/Projects/Unity/Pickle/Packages/com.hamersoft.pickle"
     ```
     to `dependencies`, and add `"testables": ["com.hamersoft.pickle"]`.
  3. Run `unity pipeline install --project-path <that project>` to add `com.unity.pipeline` for
     real, resolved from the registry (don't hand-write this dependency — this command validates
     the version against the registry first).
  4. Launch the project resident (no `-quit`) per the `unity-cli` skill's persistent-headless
     pattern, then run `unity command pickle_dry_run` against it directly — this is the actual
     agent-facing behavior this card exists for. Expected: it returns
     `PickleDryRunReportFormatter`'s formatted text, not an error.
  5. Run `unity test <that project> --editor-version 6000.4.11f1 --mode EditMode --filter "PickleDryRunCommandTests"`.
     Expected: both tests from Task 5 Step 4 pass for real, for the first time.

  If any of this surfaces a real problem (wrong namespace, a reference that doesn't resolve by
  name after all, `MainThreadRequired` behaving unexpectedly), fix it here and re-run before
  moving on — this is the one task where "it compiles" was never actually checked until now.

- [ ] **Step 2: Add the (currently unverified-in-Actions) CI job**

  `packageMode: true` (used by the other two jobs) auto-generates its temporary project's
  manifest with only the package under test added — `game-ci`'s own docs don't document any way
  to add a second registry dependency to it. So, mirroring Step 1's approach rather than
  `packageMode`, append this job to `.github/workflows/test.yml`:

```yaml
  # Best-effort, like test-sample above: the Pipeline-gated satellite asmdef (Editor/Pipeline/)
  # needs com.unity.pipeline actually installed to compile at all, which packageMode's
  # auto-generated manifest has no documented way to add. This job builds its own throwaway
  # project instead, with a manifest listing both the checked-out package (as a local path
  # dependency) and com.unity.pipeline from the registry, so the satellite asmdef - and the
  # pickle_dry_run command inside it - actually compile and run here.
  test-pipeline:
    name: Test Pipeline CliCommand (editmode) [best-effort]
    runs-on: ubuntu-latest
    continue-on-error: true
    steps:
      - uses: actions/checkout@v4
        with:
          lfs: true
          path: package

      - name: Build a throwaway project depending on the package and com.unity.pipeline
        run: |
          mkdir -p project/Packages
          cat > project/Packages/manifest.json <<'EOF'
          {
            "dependencies": {
              "com.hamersoft.pickle": "file:../package",
              "com.unity.pipeline": "0.5.0-exp.1",
              "com.unity.test-framework": "1.1.33"
            },
            "testables": ["com.hamersoft.pickle"]
          }
          EOF

      - uses: game-ci/unity-test-runner@v4
        id: pipeline-tests
        env:
          UNITY_LICENSE: ${{ secrets.UNITY_LICENSE }}
          UNITY_EMAIL: ${{ secrets.UNITY_EMAIL }}
          UNITY_PASSWORD: ${{ secrets.UNITY_PASSWORD }}
        with:
          projectPath: project
          unityVersion: ${{ env.UNITY_VERSION }}
          testMode: editmode
          artifactsPath: pipeline-artifacts
          checkName: Pipeline CliCommand results
          githubToken: ${{ secrets.GITHUB_TOKEN }}

      - uses: actions/upload-artifact@v4
        if: always()
        with:
          name: Test results (pipeline)
          path: ${{ steps.pipeline-tests.outputs.artifactsPath }}
```

- [ ] **Step 3: Note this job's status honestly**

  This job is written and committed, but — unlike every other task in this plan — it has **not**
  been run anywhere, Actions or local, because it depends on `game-ci`'s hosted runner and GitHub
  CI credits are exhausted. Step 1's local run is the real evidence this feature works; this job
  is best-effort scaffolding for when credits return, and its manifest (the `file:` path, the
  pinned `com.unity.pipeline` version) may need adjusting once it actually runs once — flag that
  in the PR description rather than presenting this job as verified.

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/test.yml
git commit -m "ci: add best-effort coverage for the Pipeline-gated pickle_dry_run command"
```

---

### Task 7: Record the decision in an ADR

**Files:**
- Create: `docs/adr/0041-pickle-coverage-skill-and-dry-run-clicommand.md`

**Interfaces:** None (docs only).

- [ ] **Step 1: Write the ADR**

  Follow the shape of ADR 0038/0039/0040: Context (link the design spec and this plan, and the
  `expose-pickle-clicommands-via-unity-pipeline` board card), Decision (the two-halves summary
  from this plan's **Architecture** line, the `versionDefines`/`defineConstraints` gating choice,
  the name-based-reference convention, the CI version bump), Consequences (CI no longer directly
  tests the package's declared Unity 2021.3 minimum; the Pipeline job is best-effort/non-blocking;
  future skills ship automatically through the generalized scaffolder with no further code
  changes), References (the spec and plan paths, ADRs 0030/0038/0039/0040, the board card).

- [ ] **Step 2: Commit**

```bash
git add docs/adr/0041-pickle-coverage-skill-and-dry-run-clicommand.md
git commit -m "docs: add ADR 0041 for the pickle-coverage skill and dry-run CliCommand"
```
