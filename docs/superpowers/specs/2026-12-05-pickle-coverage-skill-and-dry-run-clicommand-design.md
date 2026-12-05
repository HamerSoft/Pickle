# Design: proactive Pickle coverage skill + warm `pickle_dry_run` CliCommand

**Card:** `expose-pickle-clicommands-via-unity-pipeline`
**Related:** `scaffold-agent-docs-and-claude-code-skill` (done), ADR 0038, ADR 0039, ADR 0040,
`plan-phase-2-ai-agent-driven-step-implementations` (done)

## Intent and why

Phase 2's goal is "make it easy for a coding agent to author and run Pickle BDD tests itself,
the same way a human would." Brainstorming surfaced that this has two independent gaps, not one:

1. **Nobody asks for Pickle coverage by name.** A person asking their agent to implement a
   feature doesn't know Pickle exists, let alone ask for a `.feature` file. Today, Pickle's
   scaffolded agent docs only help an agent that has *already decided* to write Gherkin
   (`pickle-bdd`'s skill description matches literal phrases like "write a .feature file"); the
   scaffolded `AGENTS.md` section is pure syntax reference, with no instruction to reach for
   Pickle by default. Ruben wants this closed the same way unit-test writing already is: an
   agent adds/updates Pickle coverage for a behavior change on its own initiative, unprompted,
   the way it already adds a unit test on its own initiative.
2. **A headless agent's dry-run check is slow.** `PickleDryRun.RunAll()` already exists and is
   `-executeMethod`-invocable (ADR 0030), but that means a full Editor boot per check. An agent
   iterating on step wiring needs this to be sub-second against an already-running Editor.
   Running the actual scenarios needs **no new code at all** — Pickle scenarios are real
   NUnit tests, so `unity test --filter` already runs them end-to-end (JUnit, sharding, GitHub
   annotations) alongside the rest of the consumer project's suite.

Both gaps are closed by content/skill changes plus one small, optional-dependency CliCommand —
not by a new test-execution path.

## Goals

- An agent working on a consumer project, with no mention of Pickle/Gherkin/BDD in the request,
  reliably decides on its own to add or update a `.feature` scenario when it changes
  gameplay/player-facing behavior — the same default it already applies to unit tests.
- That same agent can check its step wiring in well under a second, against a warm, already-open
  Unity Editor, with no domain reload, when `com.unity.pipeline` is installed.
- A consumer project *without* `com.unity.pipeline` installed is completely unaffected — no
  compile error, no missing-reference warning, no behavior change.
- Running the resulting scenarios stays exactly `unity test --filter ...` — no second,
  Pickle-specific test-execution surface.

## Non-goals

- A "run one scenario" CliCommand that bypasses NUnit/`ScenarioRunner` — rejected in
  brainstorming; `unity test --filter` already does this.
- A "list undefined steps" CliCommand separate from dry run — `PickleDryRun.RunAll()`'s report
  already carries missing-step detail (including `MissingStepSnippetGenerator` output); no
  second command is needed to expose it.
- Changing how `unity test`/NUnit discovers or runs Pickle scenarios. Out of scope entirely.
- Automatically *installing* `com.unity.pipeline` for a consumer, or making it a hard dependency
  of Pickle. It stays fully optional.

## Anti-goals

- An agent that adds a Pickle scenario for *every* trivial change (a typo fix, a pure refactor
  with no behavior change) — the directive text must anchor on "behavior change," matching how
  unit-test-writing judgment already works, not fire indiscriminately.
- A new skill whose broad trigger causes it to fire alongside `pickle-bdd` redundantly for the
  same task, double-loading overlapping content. (Clarification: Claude Code has no
  mutual-exclusion primitive between skill descriptions, so a request that is genuinely both a
  literal Gherkin ask and a behavior change will legitimately match both — that overlap is
  expected and fine. This anti-goal is about wording each trigger narrowly enough to avoid
  *routine* double-loading, not about building a dedup mechanism that doesn't exist.)

## Constraints

- Must not add a hard reference to `Unity.Pipeline.Commands` (assembly `Unity.Pipeline`, from
  `com.unity.pipeline`) anywhere that compiles unconditionally — that package may not be
  installed in a consumer project.
- `[CliCommand]`/`[CliArg]` are compile-time attributes; a method needs them applied at compile
  time, so there is no reflection-only way to register a command without a real reference to
  that assembly when it's present.
- `AgentDocsScaffolder.ResolveSkillTemplateSourceDir()` / `ScaffoldInto()` currently hard-code a
  single skill name (`"pickle-bdd"`), both for locating the source template under
  `ClaudeSkillTemplate~/` and for the destination `.claude/skills/pickle-bdd/`. Adding a second
  skill folder requires generalizing both, not just adding markdown files.
- Follow this package's own precedent exactly: the existing `Editor/com.hamersoft.pickle.Editor.asmdef`
  already gates itself with `defineConstraints: ["UNITY_INCLUDE_TESTS"]`; the new optional-package
  gating should use the same mechanism (`defineConstraints`), not a different one.
- **`com.unity.pipeline` requires Unity 6.0+** (confirmed in the `unity-cli` skill's own docs).
  Pickle's CI was pinned to `2022.3.16f1`, which cannot install the package at all — resolved
  during planning by bumping the pinned version to `6000.4.11f1`, a Unity 6.x build already
  installed locally (chosen over a nominal LTS patch specifically so it's actually testable).
  GitHub CI credits are exhausted for this round, so this and the Pipeline command itself are
  verified locally against that installed editor; the CI YAML is still written for when credits
  return. See the implementation plan for both tasks' verification steps.

## Approaches considered

**A. Proactive-writing half** — where does the "write Pickle by default" behavior live:

1. *Reword `pickle-bdd`'s own description* to trigger broadly. Rejected: conflates the "should I
   add coverage" decision with "how do I write a Cucumber Expression," and risks either an
   over-broad trigger that fires on everything or an under-broad one that still misses.
2. *A new, separate skill* with a deliberately broad trigger ("any gameplay/player-facing
   behavior change — decide whether to add/update a Pickle scenario, the way you'd add a unit
   test"), leaving `pickle-bdd` narrow and used as its "how" reference. Mirrors this session's
   own `using-superpowers`-then-specific-skill pattern.
3. *Only strengthen the scaffolded `AGENTS.md` section* with a short mandate line. Most reliable
   (always-loaded, no description-matching to miss) but prose easily buried next to syntax
   reference, and not something that can carry its own "going deeper" structure (the CLI-driven
   run loop).

**Picked: 2 + 3 together.** A short, prominent directive line at the top of the scaffolded
`AGENTS.md` Pickle section (the reliable always-on nudge) plus a new skill, `pickle-coverage`,
that owns the broad decision trigger *and* the headless run loop (dry-run check, then
`unity test --filter`). Option 1 is dropped entirely.

**B. Optional-dependency mechanism for the CliCommand:**

1. *Reflection-based discovery*, no hard asmdef reference. Rejected per the Constraints section:
   `[CliCommand]` must be applied at compile time, so this doesn't actually avoid needing the
   reference when the package is present — it just adds complexity for no benefit.
2. *A satellite Editor asmdef gated by `versionDefines` + `defineConstraints`*, referencing
   `Unity.Pipeline` only when `com.unity.pipeline` is installed, exactly mirroring Pickle's
   existing `UNITY_INCLUDE_TESTS` gating. **Picked** — it's the standard Unity idiom for optional
   package integrations and reuses a pattern already proven in this codebase.

## Decided

- **New skill `pickle-coverage`**, shipped the same way `pickle-bdd` is (via
  `ClaudeSkillTemplate~/pickle-coverage/`, copied by a generalized `AgentDocsWriter.CopySkillFiles`
  into `.claude/skills/pickle-coverage/`). Its description triggers on implementing, fixing, or
  changing gameplay/player-facing behavior — not on literal Gherkin phrasing — and its body:
  1. States the default: add or update a `.feature` scenario covering the behavior change,
     the same way you'd add a unit test; points to `pickle-bdd` for exact syntax.
  2. Documents the headless loop: `unity command pickle_dry_run` (warm, sub-second check, only
     when `com.unity.pipeline`/`unity mcp` are available) before `unity test --filter ...` (the
     real run, always available, zero new code).
- **`AgentDocsContent.AgentsSectionBody`** gets a short directive line added near the top of the
  Pickle section (above "Writing a scenario"), e.g. "When you add or change behavior, add or
  update a `.feature` scenario for it, the same way you'd add a unit test" — kept to roughly one
  or two sentences so it reads as a default, not a wall of policy text.
- **`AgentDocsScaffolder`** stops hard-coding `"pickle-bdd"`: `ResolveSkillTemplateSourceDir`
  becomes "list every subfolder of `ClaudeSkillTemplate~/`," and `ScaffoldInto` copies each to
  `.claude/skills/<that subfolder's name>/`, so both `pickle-bdd` and `pickle-coverage` ship
  from one scaffold run with no further special-casing.
- **New satellite Editor asmdef** (e.g. `Editor/Pipeline/com.hamersoft.pickle.Editor.Pipeline.asmdef`),
  referencing the existing `com.hamersoft.pickle.Editor` asmdef (to call `PickleDryRun.RunAll()`)
  plus `Unity.Pipeline`, with:
  - `versionDefines`: `{ "name": "com.unity.pipeline", "expression": "0.0.0", "define": "PICKLE_PIPELINE" }`
    (defines `PICKLE_PIPELINE` whenever any version of the package is installed).
  - `defineConstraints`: `["PICKLE_PIPELINE"]`, plus `includePlatforms: ["Editor"]` — **not**
    `UNITY_INCLUDE_TESTS` (superseded: see the Constraints section below — that symbol is only
    set for an embedded package install or one a consumer's manifest explicitly lists under
    `testables`, never for an ordinary, non-testable real-world install, which is how most
    consumers use a package like this; it was removed from Pickle's other asmdefs for exactly
    that reason during this plan's implementation). When
    `com.unity.pipeline` isn't installed, Unity excludes this whole asmdef from compilation, so
    a missing reference to `Unity.Pipeline` never becomes a compile error.
- **One new `[CliCommand]`**, `pickle_dry_run`, wrapping `PickleDryRun.RunAll()` and formatting
  its `PickleDryRunReport` as a human-readable string (reusing `DryRunMenu`'s existing message
  shapes: "every step resolves to a binding" on success, one line per failure with feature/
  scenario/step/exception otherwise) — this is the return value a CLI/MCP caller sees. No
  parameters.
- **Formatter location:** `DryRunMenu` currently has no extractable formatter — it's inline
  `Debug.Log`/`Debug.LogError` calls, nothing returns a string. Extract a shared
  `PickleDryRunReport → string` formatting method into the existing, always-compiled
  `com.hamersoft.pickle.Editor` asmdef, called by both `DryRunMenu` (unchanged behavior, now via
  the shared method) and the new `pickle_dry_run` command. Keeps the two outputs in sync and —
  since this logic lives outside the Pipeline-gated satellite asmdef — keeps it covered by the
  existing, always-on CI even though the CliCommand wrapper itself can't be.
- **CI coverage for the satellite asmdef:** the existing CI (`.github/workflows/test.yml`,
  `packageMode: true`, no `com.unity.pipeline` in `Packages/manifest.json`) never compiles the
  new satellite asmdef, same situation `Samples~/SphereDemo` is already in. Confirmed with
  Ruben: add both — keep the existing CI job exactly as-is (consumers/CI without
  `com.unity.pipeline` stay fully supported, zero change), **and** add a new CI job, mirroring
  `Samples~/SphereDemo`'s `continue-on-error: true` pattern, that installs `com.unity.pipeline`
  from the UPM registry so the `pickle_dry_run` command gets real automated coverage.
- **`pickle-coverage`'s dry-run-vs-fallback detection:** `unity command <name>` requires a
  reachable, already-running Editor with a live Pipeline server — package-installed is necessary
  but not sufficient, and calling it against a cold project can hang. The skill instructs probing
  with `unity status` (or an equivalent cheap reachability check) first, and only using
  `unity command pickle_dry_run` when that succeeds; otherwise it falls straight through to
  `unity test --filter ...` without attempting the warm check.

## Left to the builder

- Exact method signature/class name/namespace for the `pickle_dry_run` command, and whether
  `MainThreadRequired` can safely be `false` (dry run touches no `UnityEngine`/scene APIs today,
  only reflection and file I/O, but confirm against a real `com.unity.pipeline` install before
  deviating from the attribute's safer `true` default).
- Whether `Unity.Pipeline` should be referenced by GUID or by assembly-name string in the new
  asmdef's `references` array — verify which resolves correctly once `com.unity.pipeline` is
  actually installed in a test project; this doesn't affect consumers without the package either
  way, since the whole asmdef is excluded for them.
- `pickle-coverage`'s exact skill description wording (the trigger text itself) and its
  `references/` sub-docs, if any — follow `pickle-bdd`'s existing structure/tone.
- The exact wording and placement of the new one-to-two-sentence directive line in
  `AgentDocsContent.AgentsSectionBody`.
- Test coverage for the generalized `AgentDocsScaffolder`/`AgentDocsWriter` (multi-skill copy,
  still idempotent, still fails closed on a half-resolved source dir), for the extracted shared
  formatter, and — in the new pipeline-installed CI job — for the `pickle_dry_run` command itself.
- A new ADR (next number after 0040) recording this decision, following the 0038→0040 lineage,
  once implemented.
- Whether `CHANGELOG.md`/package version need a bump — follow this package's existing release
  convention.
