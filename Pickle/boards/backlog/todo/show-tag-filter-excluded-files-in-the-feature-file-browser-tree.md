---
title: Show, at a glance in the Feature File Browser tree, which files have excluded scenarios
reporter: Ruben Hamers
labels:
    - group-4-hook-system
priority: low
links:
    - type: relates-to
      card: expose-tag-expressions-in-the-feature-file-browser-test-runner-ui
    - type: relates-to
      card: support-tag-expressions-for-hooks-and-filters
---

## Behaviour

`expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` added a tag filter field to
the Feature File Browser and marks excluded scenarios in the preview pane - but only for the one
feature file currently selected. There is no way to tell, scanning the tree on the left, which
files even have a scenario the active filter would exclude without clicking into each one.

Deliberately scoped out, not rejected, when that card was built (2026-11-30) - it was explicitly
limited to the per-file preview to keep the change small for a low-priority card.

## Open Questions

- What should the tree-level indicator look like - a count badge (e.g. "(2 excluded)"), an icon,
  a text/color change on the node label, or something else?
- Should a folder node roll up an indicator when any descendant file has exclusions, or only leaf
  file nodes get one?
- Computing this for every file in the tree means parsing every feature file up front (via
  `GherkinDocumentLoader.Load` + `ScenarioFilterAnnotator.Annotate`) rather than only the selected
  one - is that eager cost acceptable for a large project, or does this need per-file caching
  (invalidated by `FeatureFileChangeWatcher`, the same signal the tree's own live-refresh already
  uses)?
