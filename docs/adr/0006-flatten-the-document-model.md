# 0006. Flatten the Gherkin document model

**Status:** Accepted
**Date:** 2026-11-05

## Context

Gherkin's grammar has structural features - `Rule:` blocks, and a Scenario Outline with
multiple `Examples:` blocks - that could be modeled as their own distinct types and threaded
through parsing, execution, and reporting as special cases, or normalized away as early as
possible.

## Decision

Pickle's own document model (`PickleDocumentModel.cs`) normalizes these away during parsing:
a `Rule:` block is not a distinct type - its Background is prepended to each of its scenarios'
steps (after the Feature's own Background), and its tags are merged onto each scenario, so the
rest of the package never has to know Rules exist. `PickleExamples` concatenates **every**
`Examples:` block of one outline in file order (not just the first), with `Columns` as the
union of every block's headers and `RowTags` carrying each row's own block's tags.

## Consequences

- Execution, outline expansion, and reporting only ever deal with "a scenario has some steps
  and maybe one examples table" - no `Rule`-aware or multi-`Examples`-aware branching anywhere
  downstream of parsing.
- All of that normalization complexity is concentrated in one place
  (`GherkinDocumentLoader`/`PickleDocumentModel`), which is where a future Gherkin grammar
  feature would need to be absorbed too.

## References

- `docs/ARCHITECTURE.md` - "A flat document model."
- `Editor/Parsing/PickleDocumentModel.cs`, `Editor/Parsing/GherkinDocumentLoader.cs`.
