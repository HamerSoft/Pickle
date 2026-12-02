# Scaffold Agent Docs: CLI Entry Point — Design

## Intent / Why

The `Tools/HamerSoft/Pickle/Scaffold Agent Docs` Editor menu item (`AgentDocsScaffolder`, shipped under ADR 0038) writes a vendor-neutral `AGENTS.md` section and the `.claude/skills/pickle-bdd/` Claude Code skill files into a consuming project. Today it is only reachable by clicking the menu item inside an open Editor. A user driving their project from a terminal (CI bootstrap, a scripted project setup, a coding agent) has no way to install the skill without opening the GUI.

`PickleDryRun.RunAll()` already establishes the package's one precedent for a CLI-callable entry: a `public static`, parameterless method that is both the `[MenuItem]` callback and the target of `Unity -batchmode -executeMethod`. This change gives `AgentDocsScaffolder` the same shape.

## Goals

- Make `AgentDocsScaffolder.Scaffold()` callable via `-executeMethod` from the Unity CLI, with no new dependency.
- A conflicting/ambiguous existing `AGENTS.md` (unbalanced or duplicate markers) must fail loudly under CLI/CI invocation, not silently exit 0.

## Non-goals / Anti-goals

- No `com.unity.pipeline` dependency, no `[CliCommand]` registration, no `unity command` / `unity run --command` / `unity mcp` exposure. That remains the separate, still-`todo`, scope-undecided card `expose-pickle-clicommands-via-unity-pipeline.md`. This change must not be mistaken for closing that card.
- No change to `AgentDocsMerge` / `AgentDocsWriter` / `AgentDocsContent` merge semantics or content.
- Anti-goal: a CLI run that reports success (exit 0) while leaving `AGENTS.md` untouched because of an unresolved marker conflict.

## Constraints

- Must follow the existing `PickleDryRun.RunAll()` precedent shape exactly: one public static parameterless method serves both the menu item and the CLI entry point (Unity's `-executeMethod` cannot pass arguments, and the method must be `public` for Unity to invoke it via reflection from the CLI — it is currently `internal`).
- Target Unity version in practice is 2022.3.16f1 (per ADR 0038); no C# 11 raw string literals.

## Approaches Considered

1. **Add a new wrapper method** (e.g. `ScaffoldFromCli()`) that calls the existing `internal Scaffold()`/`ScaffoldInto()`. Rejected: adds a second entry point with no behavioral difference from the existing one, diverging from the `RunAll()` precedent of a single shared entry point.
2. **Make `Scaffold()` public, throw on `Ambiguous`** (chosen). Minimal diff, exact precedent match, and gives CLI/CI a hard failure signal (non-zero exit via unhandled exception) on the one case that must not pass silently.
3. **Make `Scaffold()` public, keep log-only on `Ambiguous`**, matching `PickleDryRun`'s "exit-code decisions left to the CI wrapper script" (ADR 0030) philosophy. Rejected per explicit decision: this specific feature writes files a human/agent depends on existing correctly; a silent no-op on conflict is worse here than for a dry-run report, so loud failure was chosen over consistency with the dry-run precedent.

## Decision

- `AgentDocsScaffolder.Scaffold()` changes from `internal static void` to `public static void`. No new method.
- On `AgentDocsMergeStatus.Ambiguous` (either the AGENTS.md write or future extension), `Scaffold()` throws an `InvalidOperationException` (or similarly descriptive exception type) with a message naming the conflicting file and that it was left untouched, instead of only logging `Debug.LogError`. Under `-executeMethod`, an unhandled exception makes the Unity Editor process exit non-zero, which is what CLI/CI callers need to detect failure.
- The skill-files write (`WriteSkillFiles`) has no merge/ambiguity concept today (unconditional overwrite) — no change needed there.
- Docs: add a one-line CLI invocation example to `README.md` next to the existing agent-docs bullet, and a matching line to `docs/ARCHITECTURE.md`'s Tooling section (mirroring the existing `DryRunMenu`/`PickleDryRun.RunAll()` line). ADRs in this project are never edited in place for a new decision (`docs/adr/README.md`): this gets its own new ADR (`0039`) rather than an edit to ADR 0038, so it's not read as retroactively covering a decision ADR 0038 explicitly deferred.

## Left to the builder

- Exact exception type/message wording (something descriptive naming the path and "left untouched" is sufficient).
- Exact phrasing of the README CLI line and the ADR 0038 clarification line.
- Whether the throw happens inside `Scaffold()` itself or is surfaced by checking the `AgentDocsMergeResult.Status` returned by `AgentDocsWriter.WriteAgentsSection` — implementer's call, consistent with existing code structure.
