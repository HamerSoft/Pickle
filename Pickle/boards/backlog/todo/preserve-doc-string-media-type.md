---
title: Preserve doc string media type
reporter: Ruben Hamers
priority: low
labels:
    - group-6-parsing-model-robustness
---

## Behaviour

**Checked directly against the current code:** `GherkinDocumentLoader.MapStep` keeps only
`docString.Content` from the parsed doc string; `PickleStep.DocString` is a plain `string`. The
Gherkin spec allows an optional media type on a doc string (e.g. ` ```json `), and Cucumber-JVM/JS
expose it (`DocString` type, `DocStringType` transformers) so a step can parse the payload
differently depending on whether it's JSON, XML, or plain text.

Pickle parses the media type (the vendored Gherkin parser gives it to `MapStep`) and then throws
it away. A step receiving a JSON or YAML payload today has no way to know that's what it got
without re-detecting it itself.

Found while comparing Pickle against the Gherkin spec and Cucumber/Reqnroll (gap analysis,
2026-11-24).

## Open Questions

- Does this need a `DocString` wrapper type (content + media type) in place of the current plain
  `string`, and if so, is that a breaking change for existing step signatures that already take a
  trailing `string` doc string parameter?
