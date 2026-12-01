---
title: Dim fully-excluded files/folders in the Feature File Browser tree
date: 2026-12-01
reporter: Ruben Hamers
status: design
---

# Dim fully-excluded files/folders in the Feature File Browser tree

## Intent and why

`expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` (done)
added a tag filter field to the Feature File Browser and marks excluded
scenarios in the preview pane - but only for the one feature file currently
selected. There is no way to tell, scanning the tree on the left, which
files even have excluded scenarios without clicking into each one.
Deliberately scoped out, not rejected, when that card was built.

This card gives the tree (`FeatureFileTree`/`FeatureFileBrowserWindow`) a
dimmed visual state for a file node whose *every* scenario the active
`PickleTagFilter` would exclude, and for a folder node whose every
descendant file is itself dimmed - so a fully-irrelevant file or folder
(under the current filter) is visible at a glance, without opening it.

## Goals

- A file node dims when every scenario in that file would be excluded by
  `PickleTagFilter.Expression` - the same dim visual language the preview
  pane already uses for excluded scenario lines (`opacity = 0.5f`).
- A folder node dims when every file beneath it (recursively) is itself
  dimmed.
- Updates live: on filter-text change, on `FeatureFileChangeWatcher`'s
  existing change signal (file added/removed/edited), and on window open
  with a persisted filter.
- Dimmed nodes stay fully selectable/clickable - dimming is visual only,
  consistent with the preview pane's existing scenario dimming.
- No active filter (empty expression) -> no node dims.

## Non-goals

- No count/badge for partial exclusion (e.g. "2 of 5 excluded"). Decided
  in conversation: a file with *some* but not all scenarios excluded stays
  undimmed - that detail is only visible by opening the file, same as today.
- No new icon assets - dimming (opacity on the existing `Label`) only.
- No change to `ScenarioFilterAnnotator`'s per-line preview-pane logic -
  this is a new, lighter-weight whole-file/whole-folder check alongside it.

## Anti-goals

- Reopening partial-exclusion visibility at the tree level - explicitly
  deferred, a future card if ever wanted.
- Re-parsing every feature file on every keystroke in the tag filter field.

## Constraints

- Reuses `PickleTagFilter.Matches` - single source of truth, no second
  tag-matching implementation.
- A file that fails to parse (`PickleParseException`) is treated as "not
  fully excluded" (shown normal) - matches the preview pane's existing
  failure handling.
- UI Toolkit only (existing window constraint).

## Approaches considered (decided in conversation with Ruben)

1. **Visual treatment** - count badge vs. icon vs. dim-only. Decided:
   dim-only ("grey items out / disable them"), fully-excluded semantics
   only (no partial indicator) - cheapest to build, no new assets, matches
   the preview pane's existing dimming language.
2. **Folder rollup** - aggregate vs. leaf-only. Decided: aggregate - "a
   folder can be greyed out completely if all scenarios are greyed out."
3. **Eager-parsing cost** - parse on demand per click (today's behavior)
   vs. cache. Decided: cache. Parse each file once, cache the per-scenario
   tag-sets (not full line annotations - the tree doesn't need per-line
   data), invalidated wholesale on the same `FeatureFileChangeWatcher`
   event `RefreshTree` already listens to. A filter-text change only
   re-runs the cheap `PickleTagFilter.Matches` check against the cache -
   no reparsing.

## What's left to the builder (my calls, stated so Ruben can correct them)

1. **Data model**: add a mutable `internal bool FullyExcluded { get; set; }`
   to `FeatureFileTreeNode`, default `false`.
2. **Whole-feature check**: a new pure method (e.g.
   `FeatureExclusionChecker.IsFullyExcluded(PickleFeature feature)`) -
   true iff every scenario's cases (`ScenarioStepListBuilder.Build` +
   `PickleTagFilter.Matches`) all fail. Same core logic
   `ScenarioFilterAnnotator` already computes per scenario
   (`currentExcluded`), lifted to feature level, with no raw lines needed.
3. **Cache**: `Dictionary<string assetPath, ...caseTagSets>` populated by
   parsing each file once (`GherkinDocumentLoader.Load` +
   `ScenarioStepListBuilder.Build` per scenario), keyed by `AssetPath`.
   Rebuilt wholesale in `CreateGUI` and every `RefreshTree`. A file that
   throws `PickleParseException` is omitted (treated as "not fully
   excluded").
4. **Recomputing flags**: a pure function over
   `(CurrentTreeRoots, cache, PickleTagFilter.Expression)`: sets each file
   node's flag from the cache (`false` if filter empty or file uncached),
   then a bottom-up pass sets each folder's flag = AND of its children's
   flags (an empty folder is `false`, not vacuously `true`). Runs after
   every tree (re)build, and again - cheaply, no reparsing - every time
   `ApplyTagFilterExpression` changes the filter.
5. **Rendering**: `bindItem` reads `FullyExcluded` and sets
   `label.style.opacity` (0.5f / 1f, both branches always explicit - same
   detached-panel default-opacity gotcha already documented in
   `OnFeatureFileSelected`). After a filter-text-only change (no tree
   structure change), call `TreeViewElement.Rebuild()` to re-bind visible
   rows - cheaper than `RefreshTree`'s full rediscovery.
6. **Selectability**: opacity-only, no `SetEnabled(false)` - a dimmed node
   stays clickable, consistent with the preview pane's scenario dimming.
7. **Testability**: the exclusion check is a pure static method, directly
   unit-testable like `ScenarioFilterAnnotator`; cache population reuses
   the window's existing overridable `DiscoverFeatureFiles`/
   `ResolveAbsolutePath` delegates - no new DI needed.

## Open items deferred (not blocking this card)

- Partial-exclusion visibility at the tree level (badge/count) - possible
  future card.
