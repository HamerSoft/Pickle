# Scaffold Agent Docs CLI Entry Point Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make `AgentDocsScaffolder.Scaffold()` callable from the Unity CLI via `-executeMethod`, and make it fail loudly (throw) instead of merely logging when an existing `AGENTS.md` has an ambiguous Pickle-managed block.

**Architecture:** `Scaffold()` changes from `internal` to `public` so it can be targeted by `-executeMethod` — no new method, mirroring the existing `PickleDryRun.RunAll()` / `DryRunMenu` precedent of one public static parameterless method serving both the menu item and the CLI. `ScaffoldInto(string projectRoot)`'s existing `Ambiguous`-status branch throws instead of only `Debug.LogError`-ing.

**Tech Stack:** C# (Unity 2022.3.16f1 target), NUnit (EditMode tests), Unity Editor `MenuItem`/`-executeMethod`.

**Spec:** `docs/superpowers/specs/2026-12-02-scaffold-agent-docs-cli-entry-design.md`

## Global Constraints

- No new dependency, no `com.unity.pipeline`, no `[CliCommand]` — stays entirely outside `expose-pickle-clicommands-via-unity-pipeline`'s scope.
- `Scaffold()` must stay parameterless and public (Unity's `-executeMethod` cannot pass arguments and requires a public method).
- No change to `AgentDocsMerge`'s merge semantics, `AgentDocsWriter`'s I/O, or `AgentDocsContent`'s content.
- Target Unity 2022.3.16f1 — no C# 11 raw string literals (per ADR 0038).
- New ADR is `0039` (confirmed unused); ADRs are never edited in place for a new decision (`docs/adr/README.md`).

## Review Focus

- **Existing ambiguous-`AGENTS.md` test asserted log-only behavior** (`AgentDocsScaffolderTests.ScaffoldInto_AmbiguousExistingAgentsMd_LogsErrorAndDoesNotModifyIt`) — must be updated to assert the throw, or it will fail after this change for the right reason but for an un-reviewed diff.
- **`ScaffoldInto()` is called directly by two other passing tests** (`ScaffoldInto_WritesAgentsMdAndAllSkillFiles`, `ScaffoldInto_RunTwice_LeavesExactlyOneBlock`) on the non-ambiguous path — must keep passing unchanged, since only the `Ambiguous` branch's behavior changes.
- **File must stay untouched when ambiguous** — the throw must happen without `AgentDocsWriter.WriteAgentsSection` or anything downstream writing to `agentsMdPath`; `WriteAgentsSection` already skips the file write for `Ambiguous` (it only skips `File.WriteAllText` when `Status != Ambiguous`), so the test must still assert file content is unchanged after the throw.
- **`Scaffold()`'s menu-item behavior for the ambiguous case** — clicking the menu with an ambiguous `AGENTS.md` now throws instead of showing a log-only error; this is an intentional, in-scope behavior change (per spec), not a regression to hide, so it needs no special-casing to keep the old log-only path for the menu.
- **Skill-files write path is unaffected** — `WriteSkillFiles` has no ambiguity concept; confirm no test or step implies it needs one.

---

### Task 1: Public CLI entry point + loud failure on ambiguous `AGENTS.md`

**Files:**
- Modify: `Editor/Tooling/AgentDocsScaffolder.cs`
- Modify: `Tests/Editor/Tooling/AgentDocsScaffolderTests.cs`

**Interfaces:**
- Consumes: `AgentDocsWriter.WriteAgentsSection(string, string) -> AgentDocsMergeResult` (unchanged, existing), `AgentDocsMergeStatus` enum (unchanged, existing), `AgentDocsContent.AgentsSectionBody` / `AgentDocsContent.SkillFiles` (unchanged, existing).
- Produces: `AgentDocsScaffolder.Scaffold()` — now `public static void` (was `internal`), invocable via `Unity -batchmode -quit -projectPath <path> -executeMethod HamerSoft.Pickle.Editor.Tooling.AgentDocsScaffolder.Scaffold`. `AgentDocsScaffolder.ScaffoldInto(string projectRoot)` keeps its existing `internal static void` signature but now throws `System.InvalidOperationException` on an ambiguous existing `AGENTS.md` instead of only logging.

- [ ] **Step 1: Update the existing ambiguous-case test to expect a throw, not a log**

Replace the body of `ScaffoldInto_AmbiguousExistingAgentsMd_LogsErrorAndDoesNotModifyIt` in `Tests/Editor/Tooling/AgentDocsScaffolderTests.cs` (rename it `ScaffoldInto_AmbiguousExistingAgentsMd_ThrowsAndDoesNotModifyIt`) with:

```csharp
[Test]
public void ScaffoldInto_AmbiguousExistingAgentsMd_ThrowsAndDoesNotModifyIt()
{
    Directory.CreateDirectory(m_TempDir);
    var agentsMdPath = Path.Combine(m_TempDir, "AGENTS.md");
    var ambiguous = $"{AgentDocsMerge.BeginMarker}\nA\n{AgentDocsMerge.EndMarker}\n{AgentDocsMerge.BeginMarker}\nB\n{AgentDocsMerge.EndMarker}\n";
    File.WriteAllText(agentsMdPath, ambiguous);

    Assert.Throws<InvalidOperationException>(() => AgentDocsScaffolder.ScaffoldInto(m_TempDir));

    Assert.AreEqual(ambiguous, File.ReadAllText(agentsMdPath));
}
```

Remove the now-unused `using UnityEngine.TestTools;` line if `LogAssert` is no longer referenced anywhere else in the file.

- [ ] **Step 2: Run the test suite to verify the new test fails**

Run the EditMode tests for `AgentDocsScaffolderTests` (via Unity's Test Runner, or the project's existing CLI test-run entry point if one is already documented for this assembly).
Expected: `ScaffoldInto_AmbiguousExistingAgentsMd_ThrowsAndDoesNotModifyIt` FAILS (no exception thrown yet — `ScaffoldInto` still only logs). The other two existing tests in the file still PASS.

- [ ] **Step 3: Make `Scaffold()` public and make the ambiguous branch throw**

In `Editor/Tooling/AgentDocsScaffolder.cs`:
- Change `internal static void Scaffold()` (line 19) to `public static void Scaffold()`.
- In `ScaffoldInto(string projectRoot)`, replace the `if (result.Status == AgentDocsMergeStatus.Ambiguous) Debug.LogError(...)` branch with a throw:

```csharp
if (result.Status == AgentDocsMergeStatus.Ambiguous)
    throw new InvalidOperationException($"Pickle: found more than one Pickle-managed block in '{agentsMdPath}'; leaving it untouched - resolve the duplicate block manually.");
```
- Add `using System;` to the file's using block for `InvalidOperationException`.
- Update the class doc comment (lines 7-13) to mention the CLI entry point, e.g. adding a sentence: "`Scaffold()` is also the `-executeMethod` entry point for CLI/CI use; an ambiguous existing `AGENTS.md` throws rather than only logging, so an unattended run fails instead of reporting success."

- [ ] **Step 4: Run the test suite to verify all `AgentDocsScaffolderTests` pass**

Run the same EditMode test command as Step 2.
Expected: all three tests in `AgentDocsScaffolderTests` PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/AgentDocsScaffolder.cs Tests/Editor/Tooling/AgentDocsScaffolderTests.cs
git commit -m "feat: make Scaffold Agent Docs CLI-invocable and fail loudly on ambiguous AGENTS.md"
```

---

### Task 2: Docs — README, ARCHITECTURE, ADR 0039

**Files:**
- Modify: `README.md`
- Modify: `docs/ARCHITECTURE.md`
- Create: `docs/adr/0039-scaffold-agent-docs-cli-entry-point.md`
- Modify: `docs/adr/README.md`

**Interfaces:**
- Consumes: Task 1's final public API (`AgentDocsScaffolder.Scaffold()`, now public; throw-on-`Ambiguous` behavior) — doc text only, no code dependency.
- Produces: nothing other tasks consume (this is the last task).

- [ ] **Step 1: Add the CLI mention to README.md**

In `README.md`, change the existing "Agent-facing docs" bullet (currently starting `- **Agent-facing docs** (`Tools/HamerSoft/Pickle/Scaffold Agent Docs`) writes a vendor-neutral`) to match the dry-run bullet's `(..., or X.Y() from CI)` phrasing:

```markdown
- **Agent-facing docs** (`Tools/HamerSoft/Pickle/Scaffold Agent Docs`, or `AgentDocsScaffolder.Scaffold()` from the CLI)
  writes a vendor-neutral `AGENTS.md` section plus a Claude Code skill (`.claude/skills/pickle-bdd/`) into your
  project, so a coding agent can write and run Pickle scenarios on its own.
```

- [ ] **Step 2: Add a Tooling-section line to docs/ARCHITECTURE.md**

In `docs/ARCHITECTURE.md`'s `### Tooling (`Editor/Tooling`)` section, directly after the existing `DryRunMenu` paragraph (ending `...reporting undefined/ambiguous steps and parse failures (ADR 0030).`), add:

```markdown
`AgentDocsScaffolder` adds `Tools/HamerSoft/Pickle/Scaffold Agent Docs`, which calls `Scaffold()` (also the
parameterless `-executeMethod` entry point for CLI/CI use): it writes a vendor-neutral `AGENTS.md` section and
the `.claude/skills/pickle-bdd/` Claude Code skill into the consumer project, throwing if an existing
`AGENTS.md`'s Pickle-managed block is ambiguous rather than letting a CLI/CI run report success while leaving
it untouched (ADR 0038, ADR 0039).
```

- [ ] **Step 3: Write ADR 0039**

Create `docs/adr/0039-scaffold-agent-docs-cli-entry-point.md` following the project's four-part ADR format (see `docs/adr/0030-dry-run-mode.md` for a similarly-scoped example):

- **Context:** `AgentDocsScaffolder` (ADR 0038) shipped menu-only. This card makes it CLI-invocable, mirroring `PickleDryRun.RunAll()`'s `-executeMethod` precedent (ADR 0030), so a terminal-driven project setup, CI bootstrap, or coding agent without an open Editor can install the `AGENTS.md` section and Claude Code skill. Explicitly out of scope: the separate, still-`todo`, scope-undecided `expose-pickle-clicommands-via-unity-pipeline` card's `com.unity.pipeline`-backed `[CliCommand]` surface — this ADR is only about the pre-existing plain `-executeMethod` mechanism.
- **Decision:** `Scaffold()` becomes `public` so `-executeMethod HamerSoft.Pickle.Editor.Tooling.AgentDocsScaffolder.Scaffold` can invoke it, with no new method, exactly mirroring `PickleDryRun.RunAll()`/`DryRunMenu`'s shape. Unlike the dry-run precedent — which leaves exit-code decisions to the caller (ADR 0030) — an `Ambiguous` existing `AGENTS.md` now makes `ScaffoldInto()` throw an `InvalidOperationException` naming the file, instead of only `Debug.LogError`-ing, so an unattended CLI/CI run fails (non-zero exit on the unhandled exception) rather than reporting success while leaving `AGENTS.md` untouched.
- **Consequences:** CLI/CI callers get a real failure signal on the one case that must not silently pass; this intentionally diverges from the dry-run philosophy of "exit code is the caller's problem," justified because this feature writes a file other tooling/agents depend on existing correctly, where dry-run only reports. Interactive menu-click use also now throws on `Ambiguous` instead of logging — accepted, since Unity surfaces an unhandled exception in the Console same as an error log, and it was already the one case worth stopping for. No change to `AgentDocsMerge`/`AgentDocsWriter`/`AgentDocsContent`. Does not touch and must not be read as resolving `expose-pickle-clicommands-via-unity-pipeline`.
- **References:** `docs/superpowers/specs/2026-12-02-scaffold-agent-docs-cli-entry-design.md`; `docs/superpowers/plans/2026-12-02-scaffold-agent-docs-cli-entry-point.md`; ADR 0038; ADR 0030; board card `Pickle/boards/backlog/todo/expose-pickle-clicommands-via-unity-pipeline.md` (related, not resolved by this); `Editor/Tooling/AgentDocsScaffolder.cs`.

- [ ] **Step 4: Add ADR 0039 to the index table in docs/adr/README.md**

Add a row after the `0038` row:

```markdown
| [0039](0039-scaffold-agent-docs-cli-entry-point.md) | Make Scaffold Agent Docs CLI-invocable; throw on ambiguous AGENTS.md instead of logging | Accepted |
```

- [ ] **Step 5: Commit**

```bash
git add README.md docs/ARCHITECTURE.md docs/adr/0039-scaffold-agent-docs-cli-entry-point.md docs/adr/README.md
git commit -m "docs: document the Scaffold Agent Docs CLI entry point (ADR 0039)"
```

Note: new `.md` files under this Unity package are picked up by Unity's `AssetDatabase` and get a matching `.meta` file generated automatically the next time the Editor imports them — per project convention (see untracked `.meta` files for other recently-added board/spec/plan `.md` files), do not hand-author a `.meta` file for `0039-scaffold-agent-docs-cli-entry-point.md`.
