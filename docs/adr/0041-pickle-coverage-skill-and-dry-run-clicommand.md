# 0041. Pickle coverage skill and dry-run CliCommand

**Status:** Accepted
**Date:** 2026-12-05

## Context

Phase 2's goal, set by the `plan-phase-2-ai-agent-driven-step-implementations` brainstorm, is
"make it easy for a coding agent to author and run Pickle BDD tests itself, the same way a human
would." ADR 0038/0039/0040 covered one slice of that - scaffolding `AGENTS.md` content and a
`pickle-bdd` Claude Code skill an agent can reach for once it has already decided to write
Gherkin. Two gaps remained, both tracked under board card
`expose-pickle-clicommands-via-unity-pipeline`
(`Pickle/boards/backlog/in-progress/expose-pickle-clicommands-via-unity-pipeline.md`):

1. Nobody asks for Pickle coverage by name. A person asking their agent to implement a feature
   doesn't know Pickle exists. `pickle-bdd`'s trigger only matches an agent that already decided
   to write a `.feature` file; nothing nudges an agent to make that decision unprompted, the way
   it already adds a unit test unprompted.
2. A headless agent's dry-run check was slow. `PickleDryRun.RunAll()` (ADR 0030) is
   `-executeMethod`-invocable, but that means a full Editor boot per check - too slow for an
   agent iterating on step wiring against an already-running Editor.

Full detail is in the design spec and implementation plan:
`docs/superpowers/specs/2026-12-05-pickle-coverage-skill-and-dry-run-clicommand-design.md` and
`docs/superpowers/plans/2026-12-05-pickle-coverage-skill-and-dry-run-clicommand.md`.

## Decision

Two independent halves, matching the plan's own framing.

**Content half - proactive default coverage:**

- A new Claude Code skill, `ClaudeSkillTemplate~/pickle-coverage/SKILL.md`, triggers on
  implementing, fixing, or changing gameplay/player-facing behavior - not on literal Gherkin
  phrasing - and directs an agent to add/update a `.feature` scenario by default, the same way
  it would add a unit test, pointing at `pickle-bdd` for exact syntax once that decision is made.
  It also documents the headless verification loop: `unity status` to probe for a reachable
  Editor, then `unity command pickle_dry_run` only if that succeeds (falling through on error),
  then `unity test --filter ...` as the step that always works regardless of `com.unity.pipeline`.
- A matching short directive paragraph was added to `AgentDocsContent.AgentsSectionBody`, just
  above "### Writing a scenario" - the vendor-neutral `AGENTS.md` section every consumer project
  gets, kept to one short paragraph so it reads as a default rather than a policy document.
- To ship a second skill folder without special-casing it, `AgentDocsScaffolder` was generalized:
  `ResolveSkillTemplateSourceDir()` (which returned one hardcoded skill's folder) became
  `ResolveSkillTemplatesRoot()` (returns the `ClaudeSkillTemplate~` directory itself), and
  `ScaffoldInto` now loops `Directory.GetDirectories(...)`, copying every skill folder it finds -
  so a future third skill ships with zero scaffolder code changes.

**Code half - the `pickle_dry_run` CliCommand:**

- A new satellite Editor asmdef, `Editor/Pipeline/com.hamersoft.pickle.Editor.Pipeline.asmdef`
  (plus a parallel test asmdef, `Tests/Editor/Pipeline/com.hamersoft.pickle.Tests.Editor.Pipeline.asmdef`),
  references the main `com.hamersoft.pickle.Editor` asmdef plus `Unity.Pipeline` **and**
  `Unity.Pipeline.Attributes`. The second reference was not in the original plan - it surfaced
  only once a live verification step actually compiled against an installed `com.unity.pipeline`
  and found `CliCommandAttribute`/`MainThreadRequired` live in `Unity.Pipeline.Attributes`, not
  transitively visible via `Unity.Pipeline` alone.
- Both asmdefs are gated via `versionDefines` (generating a `PICKLE_PIPELINE` symbol from
  `com.unity.pipeline`'s presence) + `defineConstraints: ["PICKLE_PIPELINE"]` +
  `includePlatforms: ["Editor"]` - explicitly **not** `UNITY_INCLUDE_TESTS`. A same-session,
  unrelated-but-adjacent bug fix (commit `1daf795`, landed on this branch before this plan's
  execution began) found that symbol is only set for an embedded package install or one a
  consumer's manifest explicitly lists under `testables` - never for an ordinary, non-testable
  real-world install, which is how most consumers use a package like this; using it here would
  have silently broken `pickle_dry_run` for every such consumer, the exact failure mode that fix
  exists to prevent.
- `PickleDryRunCommand.Run()` (`Editor/Pipeline/PickleDryRunCommand.cs`) is a one-line
  `[CliCommand("pickle_dry_run", ...)]`-decorated wrapper:
  `PickleDryRunReportFormatter.FormatReport(PickleDryRun.RunAll())`.
  `PickleDryRunReportFormatter` (`Editor/Execution/PickleDryRunReportFormatter.cs`) is a new,
  independently-testable extraction of formatting logic that previously lived inline in
  `DryRunMenu`'s `Debug.Log`/`Debug.LogError` calls - `DryRunMenu` now calls the shared formatter
  instead of inlining the same strings twice, and because this formatter lives in the always-
  compiled `com.hamersoft.pickle.Editor` asmdef (not the Pipeline-gated satellite), it stays
  covered by the existing, always-on CI even though the CliCommand wrapper itself can't be.
- All new cross-asmdef references use assembly-name strings (e.g.
  `"com.hamersoft.pickle.Editor"`, `"Unity.Pipeline"`, `"Unity.Pipeline.Attributes"`), not `GUID:`
  references, since a brand-new asmdef's own GUID doesn't exist until Unity imports it.

**Infrastructure:**

- CI's pinned Unity version (`.github/workflows/test.yml`'s `env.UNITY_VERSION`) moved from
  `2022.3.16f1` to `6000.4.11f1`, a Unity 6.x build already installed locally, because
  `com.unity.pipeline` requires Unity 6.0+. Verified locally against that installed editor rather
  than in GitHub Actions.
- A new best-effort `test-pipeline` CI job was added (`continue-on-error: true`, mirroring the
  existing `test-sample` job's pattern), building its own throwaway project manifest - rather than
  `game-ci`'s `packageMode`, which has no documented way to add a second registry dependency -
  with both the checked-out package and `com.unity.pipeline` pinned at `"1.0.1"`, the real version
  a live `unity pipeline install` run resolved (not the plan's original placeholder guess of
  `0.5.0-exp.1`). This job itself remains unverified in GitHub Actions; the real proof this feature
  works is a live local run: a resident Unity `6000.4.11f1` Editor, with `com.unity.pipeline`
  actually installed via `unity pipeline install`, answering `unity command pickle_dry_run` with
  real `PickleDryRunReportFormatter`-formatted text, and `PickleDryRunCommandTests` passing 2/2
  for real against that live setup.

## Consequences

- CI's pin moved from `2022.3.16f1` to `6000.4.11f1`, the version this change could actually be
  verified with locally. `package.json`'s declared Unity minimum, `"2021.3"`, was never directly
  tested in CI before this change either, and remains untested now - this change didn't newly
  cause that gap, it's pre-existing and unaffected either way.
- The `test-pipeline` CI job is best-effort and non-blocking (`continue-on-error: true`) and has
  not yet run in GitHub Actions at all; its manifest (the `file:` path, the pinned
  `com.unity.pipeline` version) may need adjusting the first time it actually runs.
- A consumer project without `com.unity.pipeline` installed sees zero compile impact from the new
  satellite asmdef or its test asmdef - both are fully excluded from compilation via
  `defineConstraints`, exercised by every change to the main (no-Pipeline) CI job.
- Future skills ship automatically through the generalized `AgentDocsScaffolder` with no further
  scaffolder code changes - only a new `ClaudeSkillTemplate~/<name>/` folder is needed.
- `DryRunMenu`'s Console output is unchanged for existing menu users; it now sources its strings
  from the shared `PickleDryRunReportFormatter` instead of inlining them, keeping the menu and the
  CliCommand's output byte-for-byte in sync.
- Documenting the Pipeline CliCommand surface, explicitly deferred by ADR 0039, is now done.

## References

- `docs/superpowers/specs/2026-12-05-pickle-coverage-skill-and-dry-run-clicommand-design.md`
- `docs/superpowers/plans/2026-12-05-pickle-coverage-skill-and-dry-run-clicommand.md`
- ADR 0030 (`docs/adr/0030-dry-run-mode.md`)
- ADR 0038 (`docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md`)
- ADR 0039 (`docs/adr/0039-scaffold-agent-docs-cli-entry-point.md`)
- ADR 0040 (`docs/adr/0040-skill-template-files-on-disk.md`)
- Board card: `Pickle/boards/backlog/in-progress/expose-pickle-clicommands-via-unity-pipeline.md`
- `ClaudeSkillTemplate~/pickle-coverage/SKILL.md`, `Editor/Tooling/AgentDocsContent.cs`,
  `Editor/Tooling/AgentDocsScaffolder.cs`
- `Editor/Pipeline/com.hamersoft.pickle.Editor.Pipeline.asmdef`,
  `Editor/Pipeline/PickleDryRunCommand.cs`, `Editor/Execution/PickleDryRunReportFormatter.cs`
- `.github/workflows/test.yml`
