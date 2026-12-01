---
title: 'Plan Phase 2: AI-agent-driven step implementations'
reporter: Ruben Hamers
labels:
    - phase-2-ai-agent-integration
priority: low
links:
    - type: relates-to
      card: scaffold-agent-docs-and-claude-code-skill
    - type: relates-to
      card: expose-pickle-clicommands-via-unity-pipeline
    - type: relates-to
      card: track-unity-spark-integration
---

## Behaviour

Phase 1 (this PR) is explicitly scoped to a deterministic, Editor-only driver, with
AI-agent-driven step implementations deferred per Ruben's original instruction ("let's
forget about agents for a moment"). Nothing has been brainstormed or planned for Phase 2
yet - this card exists purely so the deferral doesn't get forgotten, not to pre-commit to
any design.

**Resolved (2026-12-01 brainstorm):** Phase 2 is redefined away from "an LLM auto-writes
undefined step bodies at test-run time" and toward "make it easy for a coding agent to author
and run Pickle BDD tests itself, the same way a human would" - across Claude Code, OpenCode,
and (eventually) Unity Spark. Decomposed into the three linked cards above; this planning card
is done.

## Open Questions

- When is the right time to pick this up - after Phase 1 merges and the CoreCLR/CI items
  settle, or independent of those?
