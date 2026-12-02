# 0039. Make Scaffold Agent Docs CLI-invocable; throw on ambiguous AGENTS.md instead of logging

**Status:** Accepted
**Date:** 2026-12-02

## Context

`AgentDocsScaffolder` (ADR 0038) shipped menu-only: the `Tools/HamerSoft/Pickle/Scaffold Agent Docs`
menu item was the only way to write a consumer project's `AGENTS.md` section and
`.claude/skills/pickle-bdd/` Claude Code skill. This card makes it CLI-invocable, mirroring
`PickleDryRun.RunAll()`'s `-executeMethod` precedent (ADR 0030), so a terminal-driven project
setup, a CI bootstrap step, or a coding agent without an open Editor can install the skill without
clicking a menu.

Explicitly out of scope: the separate, still-`todo`, scope-undecided
`expose-pickle-clicommands-via-unity-pipeline` board card's `com.unity.pipeline`-backed
`[CliCommand]` surface (`unity command`, `unity run --command`, `unity mcp`). This ADR is only
about the pre-existing plain `-executeMethod` mechanism that `PickleDryRun` already established;
it does not add a dependency on `com.unity.pipeline` and does not resolve that other card.

## Decision

- `AgentDocsScaffolder.Scaffold()` changes from `internal` to `public`, so
  `Unity -batchmode -quit -projectPath <path> -executeMethod HamerSoft.Pickle.Editor.Tooling.AgentDocsScaffolder.Scaffold`
  can invoke it directly from the CLI. No new method: this exactly mirrors
  `PickleDryRun.RunAll()`/`DryRunMenu`'s shape of one public static parameterless method serving
  both the menu item and the CLI entry point.
- Unlike the dry-run precedent — which leaves exit-code decisions to the caller (ADR 0030) — an
  `Ambiguous` existing `AGENTS.md` now makes `ScaffoldInto(string projectRoot)` throw an
  `InvalidOperationException` naming the conflicting file, instead of only `Debug.LogError`-ing.
  Under `-executeMethod`, an unhandled exception makes the Unity Editor process exit non-zero,
  which is what an unattended CLI/CI run needs in order to detect that nothing was written.
- No change to `AgentDocsMerge`'s merge semantics, `AgentDocsWriter`'s file I/O, or
  `AgentDocsContent`'s content.

## Consequences

- CLI/CI callers get a real failure signal on the one case that must not silently pass: a
  conflicting `AGENTS.md` left untouched now fails the run instead of reporting success.
- This intentionally diverges from the dry-run philosophy of "exit code is the caller's problem"
  (ADR 0030) — justified because this feature writes a file other tooling and agents depend on
  existing correctly, where a dry run only produces a report.
- Interactive menu-click use also now throws on `Ambiguous` instead of only logging. Accepted:
  Unity surfaces an unhandled exception in the Console the same way it surfaces an error log, and
  this was already the one case in `AgentDocsScaffolder` worth stopping for.
- Does not touch, and must not be read as resolving, `expose-pickle-clicommands-via-unity-pipeline`
  — that card's `com.unity.pipeline`-backed `[CliCommand]` surface remains separate and undecided.

## References

- `docs/superpowers/specs/2026-12-02-scaffold-agent-docs-cli-entry-design.md`
- `docs/superpowers/plans/2026-12-02-scaffold-agent-docs-cli-entry-point.md`
- ADR 0038 (`docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md`)
- ADR 0030 (`docs/adr/0030-dry-run-mode.md`)
- Related board card (not resolved by this): `Pickle/boards/backlog/todo/expose-pickle-clicommands-via-unity-pipeline.md`
- `Editor/Tooling/AgentDocsScaffolder.cs`
