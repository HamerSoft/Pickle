# Move the Claude Code skill's content from C# strings to real `.md` files on disk

**Date:** 2026-12-03

## Intent and why

`AgentDocsContent.SkillFiles` (ADR 0038) holds the Claude Code skill's `SKILL.md` and three
`references/*.md` files as C# verbatim-string constants, built and written out by
`AgentDocsScaffolder`/`AgentDocsWriter`. Editing the skill means editing escaped C# strings
instead of markdown. The user wants the skill content to live as real, directly-editable `.md`
files in the package, with the scaffolder simply copying them into a consumer project's
`.claude/skills/pickle-bdd/`.

## Goals

- `SKILL.md` and `references/*.md` exist as real files in the Pickle package, editable directly
  as markdown with no C# string-escaping.
- `AgentDocsScaffolder.ScaffoldInto` copies those files, byte-for-byte, into the consumer
  project's `.claude/skills/pickle-bdd/` - no content assembly in C#.
- Re-running the scaffolder (ADR 0038's existing idempotency expectation) overwrites the
  destination with the current template content.
- Leftover code this replaces (`AgentDocsContent.SkillFiles`, `AgentDocsWriter.WriteSkillFiles`,
  and tests that exercise them as C# content) is removed, not left dead.

## Non-goals / anti-goals

- The `AGENTS.md` section (`AgentDocsContent.AgentsSectionBody`, `AgentDocsMerge`) is unchanged -
  out of scope for this card. It still needs to merge into a file the consumer may have already
  edited, which is a different problem from a straight file copy.
- No change to the CLI entry point (ADR 0039) or to `AgentDocsMerge`'s merge semantics.
- Not a general templating engine - the files are copied verbatim, no placeholder substitution.

## Constraints

- Pickle ships as a UPM package; its on-disk path differs between a local/embedded install and
  one resolved from a registry or git URL, so the copy source can't be a hardcoded relative path
  from the `.cs` file - it must be resolved at runtime via
  `UnityEditor.PackageManager.PackageInfo.FindForAssembly`.
- Any new folder actually used as a Unity asset under `Packages/com.hamersoft.pickle/` needs a
  `.meta` file Unity generates on next Editor open, which this project's own convention
  (`feedback-unity-meta-files` memory) says never to hand-author. A folder suffixed `~` (the same
  convention already used by `Samples~`) is invisible to Unity's AssetDatabase entirely, so it
  needs no `.meta` and no import - this sidesteps the constraint rather than working around it.
- Unity 2022.3.16f1 (ADR 0038): no C# 11 raw string literals; irrelevant here since the content
  moves out of C# entirely.

## Approaches considered

1. **Unity `Resources/` folder + `Resources.Load`.** Rejected: `.md` isn't a default
   `TextAsset`-recognized extension (imports as an opaque `DefaultAsset`); bundles pure
   Editor-tooling text into player builds; and reads through Unity's asset database, so an edit
   isn't visible until Unity reimports it - working against the "easier to edit" goal.
2. **Plain (non-`~`) folder under the package, read via `File.ReadAllText`.** Works, but the
   files would be imported as Unity assets (hence need `.meta` files, visible as `DefaultAsset`s
   in the Project window) for no benefit, since nothing ever loads them through the AssetDatabase.
3. **`~`-suffixed folder under the package root (chosen), resolved via `PackageInfo.FindForAssembly`,
   copied with plain `File` I/O.** No `.meta`, no AssetDatabase involvement, no build bloat, edits
   visible the instant the file is saved. Matches the package's existing `Samples~` precedent.

## Design

- New folder `ClaudeSkillTemplate~/pickle-bdd/` at the package root:
  - `SKILL.md`
  - `references/step-definitions.md`
  - `references/hooks-and-dependency-injection.md`
  - `references/parameter-types.md`
  Content is the current `AgentDocsContent.SkillFiles` values, unescaped back to plain markdown
  (e.g. `""` back to `"`).
- `AgentDocsScaffolder` gains `internal static string ResolveSkillTemplateSourceDir()`, using
  `UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AgentDocsScaffolder).Assembly)`
  to find the package's `resolvedPath`, then `Path.Combine(resolvedPath, "ClaudeSkillTemplate~", "pickle-bdd")`.
  Throws `InvalidOperationException` if the package can't be resolved (mirrors the existing
  `Ambiguous`-`AGENTS.md` fail-loud behavior from ADR 0039 rather than silently writing nothing).
- `AgentDocsWriter.WriteSkillFiles(string, IReadOnlyDictionary<string,string>)` is replaced by
  `AgentDocsWriter.CopySkillFiles(string sourceDir, string destDir)`: pure file I/O (no Unity
  API), recursively copies every file under `sourceDir` to the same relative path under
  `destDir`, creating directories as needed, overwriting existing files (keeps the re-run/upgrade
  idempotency ADR 0038 established).
- `AgentDocsScaffolder.ScaffoldInto` calls `ResolveSkillTemplateSourceDir()` then
  `AgentDocsWriter.CopySkillFiles(source, skillRoot)` instead of building from
  `AgentDocsContent.SkillFiles`.
- `AgentDocsContent.SkillFiles` is deleted entirely (leftover-code removal the user asked for),
  along with the now-unneeded `using System.Collections.Generic;` in that file if nothing else
  uses it.
- Tests that asserted on `AgentDocsContent.SkillFiles`'s C# dictionary content move to reading
  the real files via `AgentDocsScaffolder.ResolveSkillTemplateSourceDir()` - same assertions,
  new source of truth.

## What's left to the builder

- Exact wording of thrown-exception messages beyond "name the package/path that failed to
  resolve," matching the existing tone in `AgentDocsScaffolder`.
- Whether `AgentDocsScaffolderTests` derives its expected file list dynamically from the source
  directory's actual contents (preferred - avoids a second hardcoded file list drifting from the
  template) or hardcodes it; either is acceptable.
