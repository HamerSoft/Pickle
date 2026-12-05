---
title: Track Unity Spark as a future BDD integration target
reporter: Ruben Hamers
labels:
    - phase-2-ai-agent-integration
priority: low
links:
    - type: relates-to
      card: scaffold-agent-docs-and-claude-code-skill
    - type: relates-to
      card: expose-pickle-clicommands-via-unity-pipeline
---

## Behaviour

Ruben explicitly wants people using Pickle through Unity Spark to eventually benefit from BDD
too. Checked during the Phase 2 brainstorm (2026-12-01): Unity Spark (announced 2026-10-07,
a Unity/Google partnership) is a closed-beta, browser-based, prompt-to-game tool aimed at
non-coders (gamers/modders/artists), published through Google Playground. It has no public
API/SDK today, and nothing resembling a terminal, agent hook, or package-install surface has
been documented - there is nothing to integrate against yet.

This card exists purely to track that gap so it isn't forgotten, not to pre-commit to a design.
The real near-term work is the other two Phase 2 cards; keeping that agent-facing surface
(`AGENTS.md`/skill content, CliCommand exposure) vendor/tool-neutral is what gives Spark a
chance to pick it up automatically whenever it grows a relevant hook, with no Spark-specific
code written now.

## Open Questions

- Revisit trigger: Spark leaving closed beta, or Unity/Google publishing any public API, CLI,
  or agent-integration docs for it - whichever comes first.
- No action needed until one of those happens.

## Comments

<!-- Ruben Hamers -->
we will close this as wont do since Unity Spark is a web-based solution. We cannot add this package to it anyways. We did add another feature to hook into the unity cli.
