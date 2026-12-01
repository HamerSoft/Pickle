---
title: Expose Pickle dry-run/scenario commands as Unity Pipeline CliCommands
reporter: Ruben Hamers
labels:
    - phase-2-ai-agent-integration
priority: medium
links:
    - type: relates-to
      card: scaffold-agent-docs-and-claude-code-skill
    - type: relates-to
      card: track-unity-spark-integration
---

## Behaviour

Decided during the Phase 2 brainstorm (2026-12-01). Two parts:

1. **Free win, docs only.** Pickle scenarios are already real NUnit `[Test]`/`[UnityTest]`
   objects, so `unity test <project> --filter "..."` (Unity CLI) already runs them today with
   zero new code - JUnit reports, sharding, retries, GitHub annotations all come along for free.
   Document this (README + a short CLI section) so agents don't reinvent it.
2. **New code, gated behind an *optional* dependency on `com.unity.pipeline`** (so a consumer
   without that package is unaffected): register a few Pickle `[CliCommand]`s, e.g.
   `pickle_dry_run` (wraps `PickleDryRun.RunAll()`), a list-undefined-steps introspection
   command, and possibly a run-one-scenario command. Once registered, these are callable:
   - warm, via `unity command pickle_dry_run` - sub-second, no domain reload;
   - one-shot, via `unity run --command pickle_dry_run` for CI;
   - and automatically exposed as MCP tools to any agent connected through `unity mcp` - no
     bespoke MCP server code needed on Pickle's side.

## Open Questions

- How to structure the optional dependency cleanly - a separate asmdef referencing
  `Unity.Pipeline` behind a define constraint (closest to how Pickle already isolates its
  Editor-only assemblies), vs. reflection-based discovery that avoids a hard asmdef reference
  at all.
- Which Pickle operations are actually worth exposing as CliCommands beyond dry-run - a full
  run? a single scenario by name? listing discovered features/steps? Scope the first cut small.
