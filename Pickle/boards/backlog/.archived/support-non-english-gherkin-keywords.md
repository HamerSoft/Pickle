---
title: Support non-English Gherkin keywords
reporter: Ruben Hamers
priority: low
---

## Behaviour

**Checked directly against the current code:** parsing and running a non-English `.feature` file
(via the `# language: xx` header) already *works* - the vendored Gherkin parser has all 70+
spoken-language dialects built in, and step matching is text-only (`StepRegistry.Match(stepText)`
ignores the keyword), so a Dutch or French feature file executes correctly today. The gap is in
everything built on top of that:

- `ScenarioStepListBuilder.ResolveKeywords` only recognises English `Given`/`When`/`Then`, so
  undefined-step snippets generated for a non-English file suggest the wrong attribute/keyword.
- `GherkinLineRenderer` (Feature File Browser) only syntax-highlights English keywords, and
  additionally misses the English synonyms `Example:`, `Scenario Template:`, `Scenarios:`, and
  `*`.
- The built-in `Eventually` step (`EventuallySteps.cs`) is English-text-only.
- Nothing tests `# language:` at all - this gap was found by code inspection, not by a failing
  test.

Found while comparing Pickle against the Gherkin spec (gap analysis, 2026-11-24). Gherkin 33's
AST already exposes `Step.KeywordType` (Context/Action/Outcome/Conjunction) and each dialect's own
keyword lists, which is what a real fix would build on.

## Open Questions

- If picked up later: should `ResolveKeywords` use `Step.KeywordType` instead of pattern-matching
  English text, making snippet generation language-agnostic for free?
- Does the Feature File Browser's highlighter need the full dialect table, or just the English
  synonyms it's currently missing, as a smaller first step?

## Decision

Deferred, 2026-11-24: full non-English keyword support (correct snippets, syntax highlighting,
and a non-English `Eventually`) is deliberately not being built right now - recorded here so the
gap is tracked rather than silently unnoticed, not because it's rejected outright. Parsing and
running non-English feature files already works; this card is specifically about the
English-only tooling built on top of that.
