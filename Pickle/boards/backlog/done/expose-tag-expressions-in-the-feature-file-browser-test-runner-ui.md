---
title: Expose tag expressions in the Feature File Browser / Test Runner UI
reporter: Ruben Hamers
labels:
    - group-4-hook-system
priority: low
links:
    - type: relates-to
      card: support-tag-expressions-for-hooks-and-filters
---

## Behaviour

`support-tag-expressions-for-hooks-and-filters` adds a `TagExpression` parser/evaluator and a
static `PickleTagFilter`, set via a `PICKLE_TAG_FILTER` environment variable (or
programmatically) and consulted at suite-build time - deliberately CI/CLI-only for that card,
since CI is where tag-expression filtering is expected to actually run in practice.

There is currently no Editor-side way to set or see that filter: no field in the Feature File
Browser (`Editor/FeatureFileBrowser`), no indication in the Unity Test Runner window of which
scenarios a filter excluded, and no way to try a filter interactively without setting an
environment variable and reopening/relaunching the Editor.

Deliberately deferred, not rejected, when `support-tag-expressions-for-hooks-and-filters` was
scoped (2026-11-24) - see that card's "Decision"/design doc for why CI-only was chosen first.

## Open Questions

- Does this belong in the Feature File Browser window (a text field backed by an EditorPrefs/
  settings asset, read the same way `PickleTagFilter` reads the env var), or somewhere more
  native to Unity's own Test Runner window (if that's even extensible from a package)?
- Should an Editor-set filter and the CI env var compose (e.g. env var as a default, Editor
  field as an override), or should one simply win outright if both are set?
- Should the Test Runner tree show which scenarios a filter excluded (e.g. greyed out / labeled),
  or is "it's just not in the list" sufficient feedback?
