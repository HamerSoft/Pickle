# 0040. Move the Claude Code skill's content from C# strings to real `.md` files on disk

**Status:** Accepted
**Date:** 2026-12-03

## Context

ADR 0038 generated `.claude/skills/pickle-bdd/`'s `SKILL.md` and `references/*.md` files from
`AgentDocsContent.SkillFiles`, a `Dictionary<string, string>` of C# verbatim string constants
(verbatim literals chosen there specifically because this project's Unity 2022.3.16f1 compiler
rejects C# 11 raw string literals as an unsupported preview feature). That worked, but editing
the skill's guidance meant editing escaped, verbatim-quoted strings embedded in `.cs` files -
no markdown syntax highlighting, no direct preview of the rendered file, and a diff noisier than
the actual content change. The skill's content is prose meant to be read and maintained as
markdown, not generated; keeping it as C# string constants fought that purpose.

## Decision

- The skill's content now lives as real markdown files at `ClaudeSkillTemplate~/pickle-bdd/`
  (`SKILL.md` plus `references/*.md`) inside the Pickle package - byte-for-byte what
  `AgentDocsContent.SkillFiles` used to hold, just as files instead of dictionary entries. The
  `~`-suffixed folder name follows this package's existing `Samples~` precedent: Unity's
  `AssetDatabase` ignores any folder ending in `~` entirely, so these files need no `.meta`
  companions and are never imported as assets.
- `AgentDocsScaffolder.ResolveSkillTemplateSourceDir()` (`internal static`) finds this folder at
  scaffold time using `UnityEditor.PackageManager.PackageInfo.FindForAssembly`, which resolves the
  installed package's on-disk root regardless of install method (local, embedded, registry, or
  git dependency), then combines it with `ClaudeSkillTemplate~/pickle-bdd`. It throws
  `InvalidOperationException` if the package can't be resolved, rather than scaffolding nothing
  silently.
- `AgentDocsWriter.WriteSkillFiles(string, IReadOnlyDictionary<string,string>)` - which wrote the
  dictionary's in-memory strings to disk - is replaced by
  `AgentDocsWriter.CopySkillFiles(string sourceDir, string destDir)`, pure file I/O that
  recursively copies every file from the template source to the consumer project's skill folder,
  preserving the nested `references/` subfolder, overwriting on rerun so re-scaffolding (e.g.
  after upgrading Pickle) stays idempotent. `AgentDocsScaffolder.ScaffoldInto` now calls
  `CopySkillFiles(ResolveSkillTemplateSourceDir(), skillRoot)` in place of the old
  dictionary-driven write.
- `AgentDocsContent.SkillFiles` is deleted outright now that nothing references it; the six tests
  that asserted its content now read the same real files on disk via
  `ResolveSkillTemplateSourceDir()` instead, so they verify the actual shipped files rather than an
  in-memory copy of them.
- `AgentDocsContent`'s `AGENTS.md`-section string constants are unaffected - this change is scoped
  to the Claude Code skill files only.

## Consequences

- Editing the skill's guidance is now a direct markdown edit under `ClaudeSkillTemplate~/pickle-bdd/`,
  with normal markdown tooling (highlighting, preview, diffs) instead of editing escaped strings
  inside `.cs` files.
- `ClaudeSkillTemplate~` stays invisible to Unity's `AssetDatabase` exactly like `Samples~` already
  is, so this adds zero new Unity assets requiring import or `.meta` handling.
- `ResolveSkillTemplateSourceDir()`'s `PackageInfo.FindForAssembly` lookup means the scaffolder
  keeps working regardless of how a consumer installed the package (local path, embedded, Unity
  registry, or git URL), which the old dictionary-based approach never had to consider since it
  carried its content in the assembly itself.
- `AgentDocsMerge`'s `AGENTS.md` merge semantics and `AgentDocsScaffolder`'s CLI entry point
  (ADR 0039) are untouched; this card only changes where the Claude Code skill's content is
  authored and how it reaches a consumer project.

## References

- `docs/superpowers/specs/2026-12-03-skill-template-files-on-disk-design.md`
- `docs/superpowers/plans/2026-12-03-skill-template-files-on-disk.md`
- ADR 0038 (`docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md`)
- ADR 0039 (`docs/adr/0039-scaffold-agent-docs-cli-entry-point.md`)
- `ClaudeSkillTemplate~/pickle-bdd/SKILL.md`, `ClaudeSkillTemplate~/pickle-bdd/references/*.md`
- `Editor/Tooling/AgentDocsScaffolder.cs`, `Editor/Tooling/AgentDocsWriter.cs`
