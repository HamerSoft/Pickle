# CoreCLR Support Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close out all five tracked topics in `docs/CORECLR_SUPPORT.md` against a real Unity 7 (CoreCLR) alpha editor, fixing what's real without touching the still-current Unity 2022.3/Mono build's behavior.

**Architecture:** Two independent `#if UNITY_7000_0_OR_NEWER`-gated `[ClearCacheBetweenCodeLoads]` reset methods (one in `PickleFeatureRun`, one in `ScenarioRunner`) replace the "domain reload used to invalidate this for me" assumption for CoreCLR specifically. `PrettyReportCallbacks` gets a universal (non-gated) fix: defer its main-thread-only call via `EditorApplication.delayCall` instead of running it in the static constructor. One already-applied, already-verified fix (`FeatureFileAssetCreator.cs`) gets formally committed. Docs and five board cards get updated to match what was verified.

**Tech Stack:** C#, NUnit (editor tests), `Unity.Scripting.LifecycleManagement` (Unity 7000.0.0a12), verified against two separate Unity installs: `2022.3.16f1` (project: `/home/plcbo/Projects/Unity/Pickle`) and `7000.0.0a12` (project: `/home/plcbo/Projects/Unity/Pickle7Plus`, which references this package via a local `file:` path - editing this repo's files is immediately visible there).

**Spec:** `docs/superpowers/specs/2026-11-15-coreclr-support-design.md`

## Global Constraints

- Any Unity-7-only API usage (`Unity.Scripting.LifecycleManagement.*`, `AssetCreationEndAction`, `EntityId`) must be unreachable when compiling against Unity 2022.3 - gate with `#if UNITY_7000_0_OR_NEWER` (verified as the real define Unity 7000.0.0a12 emits), except where the API itself is cross-version-safe (e.g. `EditorApplication.delayCall`, which has existed since long before Unity 2022.3).
- `FeatureFileAssetCreator.cs`'s `AssetCreationEndAction`/`EntityId` change is NOT gated - that one has no `#if`, because Unity 7 requires it unconditionally (the old API is error-level obsolete there) - this file only needs to compile against Unity 7, since `Assets/Create` menu items aren't version-sensitive by design, and this file does not need to compile against 2022.3 to be acceptable here (confirm this by checking the main 2022.3 suite still passes after this change - Mono still has the old API too, so it should, but Task 1 must prove this, not assume it, since the file is shared between both projects via the same package source).
- After every task, both of the following must stay true: the main Unity 2022.3 EditMode suite is fully green (165/165 as of the current `main`), and the Unity 7000.0.0a12 EditMode suite is fully green (166/166 after Task 1).
- No change to `/home/plcbo/Projects/Unity/Pickle7Plus` itself (a different repo) - verification only reads/runs it.

## Review Focus

- A `[ClearCacheBetweenCodeLoads]` method that throws (e.g. a locking bug) must not be silently swallowed by Unity's lifecycle machinery in a way that hides a real bug - both new reset methods must be simple and directly tested by invoking them, not only trusted by inspection. (Covered: Task 2 and Task 3's own tests.)
- `PrettyReportCallbacks`'s deferred registration must still actually register before any test's `RunFinished`/`TestFinished` callback needs it - a real end-to-end run (not just a unit test) must confirm the report file still gets written. (Covered: Task 4's verification step.)
- The `#if UNITY_7000_0_OR_NEWER`-gated code must genuinely compile to nothing extra on 2022.3, not just "probably" - every task touching gated code re-runs the 2022.3 suite, not only the 7000.0.0a12 one. (Covered: every task's verification steps list both.)
- `FeatureFileAssetCreator.cs`'s fix touches a `[MenuItem]`-driven Editor feature with no existing automated test for the actual menu action (`FeatureFileAssetCreatorTests.cs` exists - check what it currently covers before assuming the compile fix alone is sufficient). (Covered: Task 1, step 1 reads that test file first.)
- Closing five board cards at once risks losing track of which one each code change actually resolves - each board-card update must name the specific commit/change that resolved it, not a blanket "see PR". (Covered: Task 6, each card gets its own specific resolution note.)

---

### Task 1: Commit the already-applied `FeatureFileAssetCreator.cs` fix

**Files:**
- Modify: `Editor/Tooling/FeatureFileAssetCreator.cs` (already edited this session - verify, don't re-derive)
- Read (no change expected): `Tests/Editor/Tooling/FeatureFileAssetCreatorTests.cs`

**Interfaces:**
- Produces: no new public API; `CreateFeatureFileAction` now derives from `UnityEditor.ProjectWindowCallback.AssetCreationEndAction` instead of `EndNameEditAction`.

- [ ] **Step 1: Read `Tests/Editor/Tooling/FeatureFileAssetCreatorTests.cs` and confirm what it covers**

It likely tests `FeatureFileAssetCreator.BuildContent` and/or `DefaultFileName` directly (both `internal`/testable without touching the `[MenuItem]`-driven `CreateFeatureFileAction`). Confirm nothing in it references `EndNameEditAction`/`int instanceId` directly (it shouldn't, since those were private implementation details) - if it does, note the deviation here and adjust the next step's expectations accordingly instead of guessing.

- [ ] **Step 2: Run both EditMode suites to confirm the current (already-fixed) state**

```bash
unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "FeatureFileAssetCreatorTests" --report-format nunit --output ./Packages/com.hamersoft.pickle/test-results-t1-2022.xml --timeout 300
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter "FeatureFileAssetCreatorTests" --report-format nunit --output ./test-results-t1-7000.xml --timeout 300
```
Expected: both exit 0, all tests in that filter pass on both. (The fix was already applied and spot-verified against the full 7000.0.0a12 suite earlier in this session - this step is the formal record for the task.)

- [ ] **Step 3: Commit**

```bash
cd /home/plcbo/Projects/Unity/Pickle/Packages/com.hamersoft.pickle
git add Editor/Tooling/FeatureFileAssetCreator.cs
git commit -m "fix: migrate FeatureFileAssetCreator off EndNameEditAction/int for Unity 7's AssetCreationEndAction/EntityId"
```

---

### Task 2: `PickleFeatureRun.Cache` - clear it between code loads under CoreCLR

**Files:**
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs` (the `PickleFeatureRun` class, around its current `Cache`/`CacheLock` fields and class-level XML doc)
- Test: `Tests/Editor/Execution/PickleFeatureRunTests.cs`

**Interfaces:**
- Produces: `PickleFeatureRun`'s private, `#if UNITY_7000_0_OR_NEWER`-gated `static void ClearCacheOnCodeReload()`, decorated `[Unity.Scripting.LifecycleManagement.ClearCacheBetweenCodeLoads]`.

- [ ] **Step 1: Write the failing test**

In `Tests/Editor/Execution/PickleFeatureRunTests.cs`, add (this file already has `using System.Reflection;`):

```csharp
#if UNITY_7000_0_OR_NEWER
[Test]
public void ClearCacheOnCodeReload_EmptiesTheSharedCache()
{
    var assembly = EmitAssemblyWithOneIgnoredAndOneLiveStepClass();
    _ = new PickleFeatureRun("F", assembly).Registry; // populates PickleFeatureRun.Cache for this assembly

    var cacheField = typeof(PickleFeatureRun).GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static);
    var cache = (System.Collections.IDictionary)cacheField.GetValue(null);
    Assert.Greater(cache.Count, 0, "sanity check: the cache was actually populated");

    var clear = typeof(PickleFeatureRun).GetMethod("ClearCacheOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
    clear.Invoke(null, null);

    Assert.AreEqual(0, cache.Count);
}
#endif
```

- [ ] **Step 2: Run the new test to verify it fails (on Unity 7 only - it doesn't exist elsewhere)**

```bash
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter "PickleFeatureRunTests" --report-format nunit --output ./test-results-t2-red.xml --timeout 300
```
Expected: FAIL - `ClearCacheOnCodeReload` doesn't exist yet (the `GetMethod` call returns null, and `clear.Invoke` throws a `NullReferenceException`).

- [ ] **Step 3: Implement the reset method and fix the stale class-doc comment**

In `GherkinSuiteAttribute.cs`, add near the top (after the existing `using` block):

```csharp
#if UNITY_7000_0_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif
```

Change the `PickleFeatureRun` class's XML doc comment - currently:
```
/// shares one scan. Unity rebuilds the domain on every recompile, which is the natural invalidation point.
```
to note the CoreCLR-era mechanism exists alongside the Mono-era assumption (exact wording is the implementer's call; it must state that under CoreCLR this is no longer automatic and name `ClearCacheOnCodeReload` as the replacement).

Add, inside `PickleFeatureRun`, near `Cache`/`CacheLock`:

```csharp
#if UNITY_7000_0_OR_NEWER
[ClearCacheBetweenCodeLoads]
static void ClearCacheOnCodeReload()
{
    lock (CacheLock)
    {
        Cache.Clear();
    }
}
#endif
```

- [ ] **Step 4: Run tests to verify they pass, on both Unity installs**

```bash
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter "PickleFeatureRunTests" --report-format nunit --output ./test-results-t2-green-7000.xml --timeout 300
unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "PickleFeatureRunTests" --report-format nunit --output ./Packages/com.hamersoft.pickle/test-results-t2-green-2022.xml --timeout 300
```
Expected: PASS on 7000.0.0a12 (including the new test); PASS on 2022.3.16f1 too (the new test doesn't exist there - `#if` strips it - so this run is purely a "nothing broke" check for the existing `PickleFeatureRunTests`).

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/PickleFeatureRunTests.cs
git commit -m "feat: clear PickleFeatureRun's shared registry cache between code loads under CoreCLR"
```

---

### Task 3: `ScenarioRunner`'s pending-cleanup statics - same mechanism

**Files:**
- Modify: `Editor/Execution/ScenarioRunner.cs`
- Test: `Tests/Editor/Execution/ScenarioRunnerTests.cs`

**Interfaces:**
- Consumes: the `#if UNITY_7000_0_OR_NEWER` / `Unity.Scripting.LifecycleManagement` pattern established in Task 2.
- Produces: `ScenarioRunner`'s private, `#if UNITY_7000_0_OR_NEWER`-gated `static void ClearPendingCleanupOnCodeReload()`, decorated `[ClearCacheBetweenCodeLoads]`.

- [ ] **Step 1: Write the failing test**

In `Tests/Editor/Execution/ScenarioRunnerTests.cs`, add near the top (after the existing `using` block):

```csharp
#if UNITY_7000_0_OR_NEWER
using System.Reflection;
#endif
```

Add, inside `ScenarioRunnerTests` (this file already has the `StartAndAbandon` helper and `ExplicitHooks` fixture it needs):

```csharp
#if UNITY_7000_0_OR_NEWER
[Test]
public void ClearPendingCleanupOnCodeReload_ClearsPendingState_SoRunPendingCleanupBecomesANoOp()
{
    StartAndAbandon(ExplicitHooks.Registry(null, nameof(ExplicitHooks.RecordingAfter)));

    var clear = typeof(ScenarioRunner).GetMethod("ClearPendingCleanupOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
    clear.Invoke(null, null);

    ScenarioRunner.RunPendingCleanup();
    CollectionAssert.IsEmpty(ExplicitHooks.Calls, "the pending scenario's after-hook must not run: the reload hook already cleared it");
    CollectionAssert.IsEmpty(ReportAccumulator.Drain());
}
#endif
```

- [ ] **Step 2: Run the new test to verify it fails**

```bash
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter "ScenarioRunnerTests" --report-format nunit --output ./test-results-t3-red.xml --timeout 300
```
Expected: FAIL - `ClearPendingCleanupOnCodeReload` doesn't exist yet (`clear` is null, `.Invoke` throws `NullReferenceException`).

- [ ] **Step 3: Implement the reset method**

In `ScenarioRunner.cs`, add the same conditional `using Unity.Scripting.LifecycleManagement;` near the top, and add inside `ScenarioRunner`, near `_pendingCleanup`/`_pendingOwner`:

```csharp
#if UNITY_7000_0_OR_NEWER
[ClearCacheBetweenCodeLoads]
static void ClearPendingCleanupOnCodeReload()
{
    _pendingCleanup = null;
    _pendingOwner = null;
}
#endif
```

- [ ] **Step 4: Run tests to verify they pass, on both Unity installs**

```bash
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter "ScenarioRunnerTests" --report-format nunit --output ./test-results-t3-green-7000.xml --timeout 300
unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "ScenarioRunnerTests" --report-format nunit --output ./Packages/com.hamersoft.pickle/test-results-t3-green-2022.xml --timeout 300
```
Expected: PASS on both (new test passes on 7000.0.0a12; every pre-existing `ScenarioRunnerTests` test still passes on both).

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/ScenarioRunner.cs Tests/Editor/Execution/ScenarioRunnerTests.cs
git commit -m "feat: clear ScenarioRunner's pending-cleanup statics between code loads under CoreCLR"
```

---

### Task 4: `PrettyReportCallbacks` - defer main-thread-only registration off the static constructor

**Files:**
- Modify: `Editor/Reporting/PrettyReportCallbacks.cs`

**Interfaces:**
- Produces: no public API change. The `[InitializeOnLoad]` static constructor now only schedules work via `EditorApplication.delayCall`; the actual `CreateInstance<TestRunnerApi>()` + `RegisterCallbacks` call moves into a new private static method.

- [ ] **Step 1: Make the change**

No failing test precedes this one (see the spec's "What's left to the builder": this change has no existing unit test and the change itself - a timing deferral of an already-correct call, not new business logic - doesn't have a meaningful NUnit-level RED state to pin; verification is the full-suite + report-file check in Step 2). Change:

```csharp
static PrettyReportCallbacks()
{
    var api = ScriptableObject.CreateInstance<TestRunnerApi>();
    api.RegisterCallbacks(new Callbacks());
}
```
to:
```csharp
static PrettyReportCallbacks()
{
    // CreateInstance<TestRunnerApi>() is main-thread-only, and a static constructor's own thread is no
    // longer guaranteed to be the main thread under CoreCLR (see docs/CORECLR_SUPPORT.md topic #2).
    // EditorApplication.delayCall always runs on the main thread.
    EditorApplication.delayCall += RegisterCallbacks;
}

private static void RegisterCallbacks()
{
    var api = ScriptableObject.CreateInstance<TestRunnerApi>();
    api.RegisterCallbacks(new Callbacks());
}
```

- [ ] **Step 2: Run both full EditMode suites, and confirm the report file is freshly written**

```bash
rm -f /home/plcbo/Projects/Unity/Pickle7Plus/Logs/pickle-report.txt
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --report-format nunit --output ./test-results-t4-7000.xml --timeout 600
ls -la /home/plcbo/Projects/Unity/Pickle7Plus/Logs/pickle-report.txt   # must now exist, with a fresh mtime
unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --report-format nunit --output ./Packages/com.hamersoft.pickle/test-results-t4-2022.xml --timeout 600
```
Expected: both suites fully green (166/166 and 165/165), and `pickle-report.txt` exists with a timestamp from this run - proof the deferred registration still fired in time to catch `RunFinished`.

- [ ] **Step 3: Commit**

```bash
git add Editor/Reporting/PrettyReportCallbacks.cs
git commit -m "fix: defer PrettyReportCallbacks' TestRunnerApi registration to a guaranteed-main-thread callback"
```

---

### Task 5: Update `docs/CORECLR_SUPPORT.md` and `docs/ARCHITECTURE.md`

**Files:**
- Modify: `docs/CORECLR_SUPPORT.md`
- Modify: `docs/ARCHITECTURE.md`

- [ ] **Step 1: Rewrite `docs/CORECLR_SUPPORT.md`'s "Tracked topics" section**

For each of the 4 numbered topics, replace "Status: not yet mitigated" with the verified resolution:
- Topic 1 (`PickleFeatureRun.Cache`): fixed in Task 2 (name the commit).
- Topic 2 (`PrettyReportCallbacks`): fixed in Task 4 (name the commit); note it did not reproduce on `7000.0.0a12` empirically, but the defensive fix stands regardless.
- Topic 3 (`ScenarioRunner`): fixed in Task 3 (name the commit).
- Add a 4th/5th entry (or fold into the above) recording: the vendored-DLL-TFM question is resolved (.NET Standard 2.0, confirmed via `strings` and a working `7000.0.0a12` run), and the Override References thread has been read and Pickle's asmdefs already match its recommendation.

Add a short table or paragraph recording the real `Unity.Scripting.LifecycleManagement` attribute names next to the guide's provisional ones (the table in the spec's "Investigation findings"), and the `AutoStaticsCleanup`-is-a-different-feature distinction, so a future reader doesn't have to re-derive it. Remove the "Open questions / to verify later" section's now-answered items; keep only what's genuinely still open (if anything).

- [ ] **Step 2: Update `docs/ARCHITECTURE.md`**

Around the `PickleFeatureRun` bullet (currently ending "...for the lifetime of the domain"), add a clause noting that under CoreCLR this is backed by the `ClearCacheOnCodeReload`/`[ClearCacheBetweenCodeLoads]` mechanism from Task 2, not the domain reload itself.

- [ ] **Step 3: Commit**

```bash
git add docs/CORECLR_SUPPORT.md docs/ARCHITECTURE.md
git commit -m "docs: record verified CoreCLR findings and the real lifecycle-attribute names"
```

---

### Task 6: Close the five CoreCLR/override-references board cards

**Files:**
- Modify (move `todo/` -> `done/`, each with a resolution note, following this board's established convention):
  - `Pickle/boards/backlog/todo/coreclr-picklefeaturerun-cache-may-block-assembly-unload.md`
  - `Pickle/boards/backlog/todo/coreclr-prettyreportcallbacks-static-ctor-may-run-off-main-thread.md`
  - `Pickle/boards/backlog/todo/coreclr-scenariorunner-pending-cleanup-statics-across-mid-run-recompile.md`
  - `Pickle/boards/backlog/todo/coreclr-verify-vendored-dll-target-framework-compatibility.md`
  - `Pickle/boards/backlog/todo/read-the-override-references-forum-thread-and-confirm-asmdefs-are-safe.md`

- [ ] **Step 1: Move each card to `done/`, each naming the specific commit/finding that resolved it**

Each card's `## Open Questions` section gets answered (not left as-is) - e.g. the cache card names the Task 2 commit and the `ClearCacheBetweenCodeLoads` mechanism; the vendored-DLL card states the confirmed TFM and how it was checked; the override-references card summarizes the thread's actual content and confirms it's unrelated to CoreCLR.

- [ ] **Step 2: Run the full EditMode suite one more time on both installs, as the closing verification for the whole plan**

```bash
unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --report-format nunit --output ./Packages/com.hamersoft.pickle/test-results-final-2022.xml --timeout 600
unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --report-format nunit --output ./test-results-final-7000.xml --timeout 600
```
Expected: 165/165 and 166/166.

- [ ] **Step 3: Commit**

```bash
git add Pickle/boards/
git commit -m "docs: close the five CoreCLR/override-references board cards"
```
