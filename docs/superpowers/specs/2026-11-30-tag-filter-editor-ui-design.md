---
title: Tag filter field in the Feature File Browser
date: 2026-11-30
reporter: Ruben Hamers
status: design
---

# Tag filter field in the Feature File Browser

## Intent and why

`support-tag-expressions-for-hooks-and-filters` (done; ADR 0026) added
`TagExpression` and a static `PickleTagFilter`, consulted once per scenario
at NUnit suite-build time (`GherkinSuiteAttribute.BuildFeatureSuite`). A
non-matching scenario is excluded from the generated fixture entirely -
deliberately, per `PickleTagFilter`'s own doc comment: "not `[Ignore]`d, not
shown greyed-out, simply never built." That filter is set via the
`PICKLE_TAG_FILTER` environment variable - CI/CLI-only on purpose, since CI
is where this is expected to actually run.

There is currently no Editor-side way to set or see that filter: no field in
the Feature File Browser, and no way to try an expression interactively
without setting an environment variable and restarting/recompiling.

This card gives the Feature File Browser (`Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs`)
a text field that sets `PickleTagFilter.Expression` directly and persists it
project-locally, plus visibility in the preview pane for which scenarios in
the selected file the current filter would exclude.

## Goals

- A text field in the Feature File Browser window where a developer can type
  a `TagExpression` (e.g. `@smoke and not @slow`) and have it immediately
  become `PickleTagFilter.Expression` - the same static filter CI already
  reads via `PICKLE_TAG_FILTER`.
- The field's value survives Editor restarts and domain reloads for that
  project, without being committed to source control.
- When a filter is set, the preview pane visibly marks which scenarios in the
  currently selected feature file it would exclude.
- An invalid expression (malformed `TagExpression`) is reported inline in the
  window, not as a console exception.

## Non-goals

- Not a Unity Test Runner window integration. See "Decisions made" for why.
- Not a change to `PickleTagFilter`'s or `GherkinSuiteAttribute`'s CI/CLI
  exclusion behavior - that stays exactly as ADR 0026 left it.
- Not full expression authoring help (no autocomplete of known tags, no
  syntax-highlighting of the expression itself). A plain text field with
  inline error text on parse failure is enough for v1.
- Not a per-feature-file or per-folder filter override - one filter, global
  to the project, exactly mirroring `PickleTagFilter.Expression`'s own single
  static value.

## Anti-goals

- Any IMGUI in this feature - UI Toolkit only, consistent with the rest of
  this window (carried over from the original Feature File Browser design).
- Reopening ADR 0026's build-time exclusion mechanism. Excluded-scenario
  visibility belongs in this window's own preview, which already parses
  feature files independently of NUnit - not in making `GherkinSuiteAttribute`
  mark scenarios `RunState.Ignored` so Test Runner shows them. That would
  change CI report shape (every CI run would carry "ignored" noise for every
  non-matching scenario) for the sake of an Editor-only convenience, and
  would revisit a decision ADR 0026 already made on purpose.
- A settings asset or `EditorPrefs` entry that lives outside this one stored
  string. No history, no per-file overrides, no structured settings object.

## Constraints

- UI Toolkit only (see Anti-goals).
- Must not change `PickleTagFilter`'s public surface in a way that breaks
  `support-tag-expressions-for-hooks-and-filters`'s existing CI/CLI contract
  or its tests (`PickleTagFilterTests.cs`).
- Persistence must be project-local and never written to a tracked file -
  this is a personal, exploratory dev-time convenience, not a team setting.

## Decisions made (Ruben's, in conversation)

- **Where the field lives**: the Feature File Browser window, not Unity's
  Test Runner window. Test Runner has no existing precedent in this codebase
  for injecting custom UI (the only existing `TestRunnerApi` integration,
  `PrettyReportCallbacks`, is reactive to run results via `ICallbacks`, not a
  window-UI customization), and the Browser already has everything needed:
  it parses feature files independently of NUnit, so it doesn't need to wait
  on or coordinate with Test Runner's own test-tree lifecycle.
- **Persistence mechanism**: `UnityEditor.EditorUserSettings.SetConfigValue` /
  `GetConfigValue`, not `EditorPrefs` and not a committed `ScriptableObject`
  asset. Backed by `Library/EditorUserSettings.asset`, which is project-scoped
  by construction (no manual key-prefixing needed to avoid bleeding across
  projects, unlike global `EditorPrefs`), persists across restarts, and is
  excluded by Unity's standard `.gitignore` - this is Unity's own idiomatic
  mechanism for "local to this project, local to this machine, never shared"
  settings (e.g. Unity's own per-project VCS preferences use it).
- **Override semantics**: the Editor field wins outright over `PICKLE_TAG_FILTER`
  whenever it's non-empty; the env var is the fallback. This isn't new
  composition logic - it falls directly out of calling
  `PickleTagFilter.Expression = <field value>`, which already overrides the
  lazily-read env var per its existing setter semantics. An empty field
  clears the filter to "always match" (`PickleTagFilter.Expression = null`) -
  **not** a return to reading `PICKLE_TAG_FILTER` fresh. `PickleTagFilter`'s
  setter has no way to "un-set" itself back to lazy env-var-reading once
  called at all (confirmed during the final review of this card's
  implementation - an earlier draft of this line claimed the field "clears
  back to the env-var default," which doesn't hold once the setter has been
  touched even once). The env var only still applies before the field is
  ever touched in a given session - see "What's left to the builder" for
  exactly when that first application happens.
- **Scope of "applies"**: the persisted filter only re-applies to
  `PickleTagFilter.Expression` when the Feature File Browser's `CreateGUI`
  runs - there is no background/`[InitializeOnLoad]` applier that makes a
  saved filter govern test runs while the window has never been opened that
  session. Saving a filter without ever revisiting the one window you set it
  in would reintroduce the same "why are scenarios missing and where is that
  controlled" surprise this card is partly trying to fix for the env var -
  keeping it scoped to the window you explicitly interact with is both the
  simpler build and the more predictable one.
- **Excluded-scenario visibility**: shown only in this window's own preview
  (greyed/marked scenario blocks), not in Unity's Test Runner tree. Test
  Runner structurally cannot show "excluded, greyed out" scenarios without
  changing `GherkinSuiteAttribute` to build-then-ignore instead of omit, and
  that change is explicitly out of scope (see Anti-goals).

## What's left to the builder (my calls, stated so Ruben can correct them)

1. **Field placement**: a new full-width row above the `TwoPaneSplitView`
   (not inside the existing per-file `previewHeader`), since the filter is
   global to the whole window, not scoped to the selected file. Label "Tag
   filter:" + a `TextField`, with an inline `Label` beneath it for a parse
   error message (hidden when the expression is valid or empty).

   ```
   ┌─────────────────────────────────────────────────────────┐
   │ Tag filter: [ @smoke and not @slow            ]          │
   ├───────────────┬─────────────────────────────────────────┤
   │ feature tree  │ [Edit] [Show in Explorer] [nvim]         │
   │               │ ─────────────────────────────────────── │
   │               │ Feature: Checkout                        │
   │               │   Scenario: happy path            @smoke │
   │               │   Scenario: timeout retry   @slow (grey) │
   └───────────────┴─────────────────────────────────────────┘
   ```

2. **Applying the field**: on every edit (`TextField`'s `RegisterValueChangedCallback`;
   debounced isn't necessary - parsing one expression is cheap), validate
   first and assign second. `PickleTagFilter.Expression`'s setter only stores
   the string - it never parses; parsing is lazy, inside the internal
   `Matches()`. Assigning before validating would let an invalid expression
   become the active filter silently and only throw later, from inside
   preview marking or a real suite build - exactly the "console exception"
   Goal 4 says to avoid. Instead: if the trimmed value is empty, treat it as
   "clear the filter" and skip parsing entirely (`TagExpression.Parse("")`
   throws "no tokens at all", but `PickleTagFilter.Matches` already treats
   empty as "always match", so parsing an empty string would wrongly flag
   clearing as an error); otherwise call `TagExpression.Parse(value)`
   directly (it's `internal`, same assembly as this window) in a try/catch
   for `PickleTagExpressionException` - the same validate-before-trusting
   pattern `HookRegistry`'s `HookEntry` constructor already uses, rather than
   wrapping the property assignment itself. On success, assign
   `PickleTagFilter.Expression = value` (or `null` for the empty case), clear
   the error label, persist the raw text via `EditorUserSettings`, and
   re-render the current preview's scenario markings. On failure, leave
   `PickleTagFilter.Expression` exactly as it was, show the exception message
   in the inline error `Label`, and still persist the raw (invalid) text so
   the user doesn't lose what they typed while fixing a typo.
3. **Reading the persisted value**: in `CreateGUI`, before building the tree,
   read `EditorUserSettings.GetConfigValue(Key)`; if non-empty, set it into
   both the `TextField` and `PickleTagFilter.Expression` via the same
   validate-then-assign path as item 2 above (a value that was valid when
   saved is always re-validated on load, never trusted blindly). If
   empty/absent, leave the field blank and leave
   `PickleTagFilter.Expression` to its own lazy env-var default - don't force
   it to empty string, since that would stomp a CI/CLI-style env var someone
   set for this same Editor session.
4. **`EditorUserSettings` key**: `"Pickle.TagFilterExpression"`, following
   this package's existing dotted-namespace-ish naming rather than inventing
   a new scheme - there's no prior `EditorUserSettings`/`EditorPrefs` usage
   anywhere in this codebase to match instead (confirmed by search), so this
   card establishes the convention.
5. **Testability**: follow this file's existing injectable-delegate pattern
   (`DiscoverFeatureFiles`, `ResolveAbsolutePath`, `CheckNvimAvailable`,
   `StartProcess` - each an `internal` `Func`/`Action` field defaulting to a
   real implementation, overridable in tests). Add `internal Func<string> ReadPersistedExpression`
   and `internal Action<string> PersistExpression` defaulting to real
   `EditorUserSettings` calls, and `internal Action<string> SetFilterExpression`
   defaulting to the real `PickleTagFilter.Expression` setter - so tests can
   verify the window's behavior without touching real `EditorUserSettings` or
   the real static `PickleTagFilter`.
6. **Marking excluded scenarios in the preview**: reuse the exact parsing
   pipeline `GherkinSuiteAttribute` itself uses - `GherkinDocumentLoader.Load`
   for the `PickleFeature`, then `ScenarioStepListBuilder.Build(feature, scenario)`
   per scenario to get the same per-case tag sets (including per-Examples-row
   tags for outlines), then `PickleTagFilter.Matches(case.Tags)` - the same
   predicate the real suite build consults. One source of truth; no second
   tag-matching implementation. Mark a `Scenario:`/`Scenario Outline:` line
   (and its step lines, up to the next `Scenario`/`Examples` keyword) as
   excluded when none of its cases match. When every case of a Scenario
   Outline is excluded, grey the whole block including its `Examples:`
   header and data table too, not just up to the `Examples:` line - a greyed
   body followed by a normally-rendered table would read as a rendering bug,
   not a deliberate boundary.
7. **Mixed-match Scenario Outlines**: when an outline has some matching and
   some non-matching Examples rows, don't grey the whole block - show it as
   included (it does produce runnable tests) with a small suffix on the
   `Examples:` line, e.g. "(2 of 5 rows excluded by filter)", rather than
   greying individual data-table rows. Full per-row marking inside the
   existing line-based preview renderer is more rework than this card's
   priority (`low`) justifies; this gives the information without it.
   `PickleDocumentModel`/`GherkinDocumentLoader` flatten every `Examples:`
   block of an outline into one combined row list with no retained per-block
   boundary, so for the rarer case of multiple `Examples:` blocks under one
   outline, put a single combined total (summed across all blocks) on the
   first `Examples:` line only - attributing counts per individual block
   would need bookkeeping the model doesn't currently carry, for a case this
   card's `low` priority doesn't justify building out.
8. **Error display component**: a plain `Label` with a distinct text color
   (not a Unity `HelpBox` - this window has no existing IMGUI dependency and
   introducing one for a single error line isn't worth it), hidden via
   `display: none` when there's nothing to show.
9. **Known caveat, documented rather than solved here**: `GherkinSuiteAttribute.BuildFrom`
   runs when NUnit/Unity's Test Runner (re)discovers tests - not reactively
   whenever `PickleTagFilter.Expression` changes. Setting the field will
   immediately change what the *preview* marks as excluded, but a scenario
   already built into Test Runner's current tree stays there until Test
   Runner itself rebuilds (its own Refresh, or a recompile). This is a
   pre-existing property of how `GherkinSuiteAttribute` already works (true
   for the env var too), not something this card introduces or can silently
   fix. Worth one line of UI copy near the field (e.g. a tooltip: "Changes
   take effect next time the Test Runner refreshes its test list") rather
   than investigating whether `TestRunnerApi` can be forced to rebuild -
   that's a bigger, separate question if it turns out to matter in practice.
10. **Code placement**: stays in the existing `FeatureFileBrowserWindow.cs`
    and its existing asmdef/namespace - this is additive to one window, not
    a new tool.

## Open items intentionally deferred (not blocking this card)

- Forcing `TestRunnerApi` to rebuild its test list when the filter changes
  (see item 9) - flagged as a possible follow-up only if the "refresh
  manually" caveat proves annoying in practice.
- Per-row marking inside Scenario Outline Examples tables (item 7) - a
  follow-up if the summary-count suffix turns out not to be enough signal.
- Any Unity Test Runner-side integration at all (custom category UI,
  surfacing the expression there) - out of scope per this card's own
  decision to keep this Browser-only; a separate future card if ever wanted.
