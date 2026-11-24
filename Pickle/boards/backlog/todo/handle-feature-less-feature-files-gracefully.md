---
title: Handle feature-less feature files gracefully
reporter: Ruben Hamers
labels:
    - group-6-parsing-model-robustness
priority: low
links:
    - type: relates-to
      card: preserve-doc-string-media-type
---

## Behaviour

**Not yet verified against the current code - flagged as an untested edge case.** The Gherkin
spec permits a `.feature` file with no `Feature:` block at all (e.g. one that's empty, or
contains only comments). `GherkinDocumentLoader` likely assumes `document.Feature` is non-null
when mapping a parsed document, which would most likely throw a `NullReferenceException` rather
than producing a clean "no scenarios in this file" result or a readable parse error.

Found while comparing Pickle against the Gherkin spec (gap analysis, 2026-11-24). No test
currently covers this case either way.

## Open Questions

- Should an empty/Feature-less file simply contribute zero tests (silently skipped), or should it
  surface the same "one failing test, isolated to this file" treatment ADR 0007 already uses for
  other bad feature files?
