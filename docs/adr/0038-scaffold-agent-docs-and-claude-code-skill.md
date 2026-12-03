# 0038. Scaffold agent-facing docs and a Claude Code skill into consumer projects

**Status:** Partially superseded by [0040](0040-skill-template-files-on-disk.md) (only the "`AgentDocsContent` is the single place to update when Pickle's agent-facing guidance needs to change" consequence, as it applies to the Claude Code skill - the skill's content now lives as real `.md` files under `ClaudeSkillTemplate~/pickle-bdd/` instead of `AgentDocsContent`; the `AGENTS.md` section and the rest of this decision are unchanged and still Accepted)
**Date:** 2026-12-01

## Context

Phase 2 was originally scoped as "an LLM auto-writes undefined step bodies at test-run time."
During the 2026-12-01 brainstorm that scope was redefined: Phase 2 is now "make it easy for a
coding agent (Claude Code, OpenCode, Cursor, etc.) to author and run Pickle BDD tests itself, the
same way a human contributor would." That brainstorm split into three linked board cards -
`scaffold-agent-docs-and-claude-code-skill` (this card), `expose-pickle-clicommands-via-unity-pipeline`,
and `track-unity-spark-integration` - plus the already-done `plan-phase-2-ai-agent-driven-step-implementations`
that recorded the redefinition itself.

This card's open questions were: (1) what idempotent marker/delimiter scheme lets a scaffolder
rewrite its own block in a consumer's `AGENTS.md` without duplicating itself or disturbing the
user's own content, and (2) whether to document the `expose-pickle-clicommands-via-unity-pipeline`
CliCommands now or later. The card suggested looking at `unity skill install`'s Codex path
(described as "strip-a-tracked-block-by-marker") as precedent; that CLI is closed-source
(compiled into a shipped binary, no local source tree to read), and the only locally available
description of its behavior is prose in its own Claude Code skill docs: detect exactly one
managed block, strip/replace it, and bail out - reporting rather than guessing - if more than one
such block is found. No marker string literal is documented anywhere to copy.

## Decision

- A new `Tools/HamerSoft/Pickle/Scaffold Agent Docs` menu item (`Editor/Tooling/AgentDocsScaffolder.cs`),
  alongside the existing `Add Gherkin Suite Marker` and `Dry Run` items at the same menu root,
  writes two things into the *consumer* project's root (`Application.dataPath`'s parent), never
  into Pickle's own package and never under `Assets/` (both outputs are plain files, not Unity
  assets, so neither needs an `AssetDatabase` import):
  - An idempotent, marker-delimited Pickle section in the project's root `AGENTS.md` (created if
    missing) - vendor-neutral content any `AGENTS.md`-reading agent can use.
  - A Claude Code skill at `.claude/skills/pickle-bdd/` (`SKILL.md` plus three `references/*.md`
    files for progressive disclosure) with the same content, plus Claude-specific triggers and a
    pointer at Pickle's own `Tests/PlayMode/EndToEnd/SampleSteps/` as worked examples.
  Claude-specific detail lives only in the skill; the `AGENTS.md` section stays tool-neutral - an
  automated test (`AgentsSectionBody_IsVendorNeutral`) guards this mechanically rather than by
  review alone.
- Idempotency (`Editor/Tooling/AgentDocsMerge.cs`) uses a literal HTML-comment marker pair,
  `<!-- BEGIN PICKLE AGENTS SECTION -->` / `<!-- END PICKLE AGENTS SECTION -->`, counted
  independently (not matched as a single BEGIN..END regex span) so a lone orphan marker can't be
  mistaken for "no block present." Zero of either marker appends a freshly wrapped block (creating
  the file if it doesn't exist). Exactly one BEGIN and one END, with BEGIN before END, is replaced
  in place, byte-for-byte preserving everything outside that span. Anything else - a lone orphan
  marker, two or more of either, or END appearing before BEGIN - is reported as ambiguous and the
  file is left completely untouched rather than guessing which span to replace. An early version
  matched `BEGIN.*?END` as one lazy regex span instead of counting independently: it treated a lone
  orphan BEGIN (no matching END) as "no block," appended a fresh block after it, and then on the
  *next* run that lazy match spanned from the orphan BEGIN through the new block's END as a single
  "existing block" - silently deleting everything the user had written in between. Counting BEGIN
  and END occurrences independently closes that gap. This is the same "detect one, strip it, bail
  if more than one" shape the `unity skill install` Codex precedent describes, since no public
  marker literal from that closed-source tool was available to copy directly.
- The logic is split into three layers purely for testability, mirroring `PickleDryRun`/`DryRunMenu`'s
  split between logic and its menu entry point: `AgentDocsMerge` (pure string logic, no file I/O),
  `AgentDocsWriter` (file I/O over explicit paths, so tests use real temp directories instead of
  Unity APIs), and `AgentDocsContent` (the actual markdown, as C# string constants - following
  `GherkinSuiteScaffolder`'s existing precedent of building generated file content in code rather
  than shipping separate template assets, which also means this card adds zero new Unity assets
  requiring import/`.meta` handling beyond its own `.cs` files). `AgentDocsScaffolder` itself is
  the thin `MenuItem` wrapper, plus an `internal static ScaffoldInto(string projectRoot)` entry
  point (visible to the test assembly via the existing `InternalsVisibleTo`) so the whole pipeline
  is exercisable from a real EditMode test against a temp directory without needing a GUI click.
- Content ships without any mention of the `expose-pickle-clicommands-via-unity-pipeline`
  CliCommands - that card is still in `todo`, undecided on scope, and not implemented. The docs
  will be updated once it lands rather than documenting a surface that doesn't exist yet.
- Raw string literals (C# 11) were the plan's original choice for `AgentDocsContent`'s multi-line
  constants, but this project targets Unity 2022.3.16f1, whose compiler rejects them as an
  unsupported preview feature (`CS8652`). Verbatim string literals (`@"..."`, doubling embedded
  `"` as `""`) give the same multi-line capability and compile cleanly with no project settings
  change.

## Consequences

- A consumer project gets a working AGENTS.md section and Claude Code skill with one menu click,
  re-runnable at any time (e.g. after upgrading Pickle) without duplicating or corrupting its
  `AGENTS.md`.
- The ambiguous-block case intentionally does nothing rather than guessing - a consumer who has
  hand-duplicated the block must resolve it themselves, with Pickle telling them exactly which
  file to look at.
- `AgentDocsContent` is the single place to update when Pickle's agent-facing guidance needs to
  change; `AgentDocsMerge`/`AgentDocsWriter` don't need touching for a pure content change.
- Documenting the CliCommands surface is explicitly deferred to a follow-up change once
  `expose-pickle-clicommands-via-unity-pipeline` lands, rather than being bundled into this card.

## References

- `docs/superpowers/plans/2026-12-01-scaffold-agent-docs-and-claude-code-skill.md`
- Board card: `Pickle/boards/backlog/in-progress/scaffold-agent-docs-and-claude-code-skill.md`
- Related board cards: `Pickle/boards/backlog/todo/expose-pickle-clicommands-via-unity-pipeline.md`,
  `Pickle/boards/backlog/todo/track-unity-spark-integration.md`,
  `Pickle/boards/backlog/done/plan-phase-2-ai-agent-driven-step-implementations.md`
- `Editor/Tooling/AgentDocsMerge.cs`, `Editor/Tooling/AgentDocsWriter.cs`,
  `Editor/Tooling/AgentDocsContent.cs`, `Editor/Tooling/AgentDocsScaffolder.cs` (the
  `Tools/HamerSoft/Pickle/Scaffold Agent Docs` menu item)
