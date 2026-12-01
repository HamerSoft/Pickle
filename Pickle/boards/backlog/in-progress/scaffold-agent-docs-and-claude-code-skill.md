---
title: Scaffold AGENTS.md section and Claude Code skill for Pickle
reporter: Ruben Hamers
labels:
    - phase-2-ai-agent-integration
priority: medium
links:
    - type: relates-to
      card: expose-pickle-clicommands-via-unity-pipeline
    - type: relates-to
      card: track-unity-spark-integration
---

## Behaviour

Decided during the Phase 2 brainstorm (2026-12-01): Phase 2 is no longer "an LLM auto-writes
undefined step bodies at test-run time." It's "make it easy for a coding agent (Claude Code,
OpenCode, Cursor, etc.) to author and run Pickle BDD tests itself, the same way a human
contributor would."

Add a new Editor menu item under `Tools/HamerSoft/Pickle/` (matching the existing
`GherkinSuiteScaffolder`/`DryRunMenu` convention in `Editor/Tooling`) that scaffolds
agent-facing guidance into the *consumer* project, not into Pickle's own repo:

- Appends an idempotent, clearly-delimited Pickle section to the project's root `AGENTS.md`
  (creating it if missing) — vendor-neutral content any AGENTS.md-reading agent picks up:
  what Pickle is, how to write `.feature` files, how to write step definitions (Cucumber
  Expressions vs raw regex), hooks/DI, the dry-run check, and where to find the built-in
  parameter types.
- Writes a proper Claude Code skill at `.claude/skills/pickle-bdd/SKILL.md` (+ reference files
  as needed) with the same content plus Claude-specific triggers/progressive disclosure.

Claude-specific detail lives only in the skill; `AGENTS.md` stays tool-neutral.

## Open Questions

- Exact marker/delimiter format for idempotent `AGENTS.md` rewrites, so re-running the
  scaffolder updates its own block without duplicating itself or touching the user's own
  content. `unity skill install`'s Codex path (strip-a-tracked-block-by-marker) is worth
  looking at as precedent before inventing a new scheme.
- Should the skill also document the CliCommands from `expose-pickle-clicommands-via-unity-pipeline`
  once that lands, or ship without them and update later?
