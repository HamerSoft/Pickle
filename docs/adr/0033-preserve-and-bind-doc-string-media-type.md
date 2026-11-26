# 0033. Preserve and bind a doc string's media type

**Status:** Accepted
**Date:** 2026-11-26

## Context

The Gherkin specification allows an optional media type on a doc string argument (e.g. the
`json` in ` ```json `), and the vendored parser reports it (`Gherkin.Ast.DocString.ContentType`,
`null` when none is written - confirmed directly against `Plugins/Gherkin.dll`).
`GherkinDocumentLoader.MapStep` kept only `docString.Content`, and `PickleStep.DocString` was a
plain `string` - a step receiving a JSON or YAML payload had no way to know that's what it got
without re-detecting it itself.

`ArgumentExtractor.Extract` binds a step method's trailing `string` parameter directly from
`step.DocString`. Changing `PickleStep.DocString`'s type, or what a trailing `string` parameter
binds to, would have broken every existing step signature of that shape.

## Decision

`PickleStep.DocString` keeps its existing type and behavior for every existing call site. A new
`DocStringMediaType` property (nullable `string`, mapped from `DocString.ContentType`) is added
alongside it, via a new optional constructor parameter defaulting to `null`.

A new type, `PickleDocString` (`Content`, `MediaType`), is added as an alternative trailing
parameter type `ArgumentExtractor.Extract` recognizes - alongside the existing, untouched `string`
and `PickleDataTable` trailing-parameter cases. A step that wants the media type declares a
trailing `PickleDocString` parameter instead of `string`; every existing step keeps compiling and
behaving exactly as before.

This follows the same additive-trailing-parameter-type pattern ADR 0018/0022 already used for
binding a step's data table to a typed `List<T>` or class alongside the raw `PickleDataTable`.

## Consequences

- Every existing step definition with a trailing `string` doc-string parameter is unaffected.
- A step that wants to branch on a doc string's format opts in by declaring a trailing
  `PickleDocString` parameter; `Content` and `MediaType` are both available.
- `PickleStep.DocStringMediaType` is never substituted by Scenario Outline placeholder handling -
  only `DocString`'s content is.

## References

- `docs/superpowers/plans/2026-11-26-group-6-parsing-model-robustness.md` and its design doc
  (`docs/superpowers/specs/2026-11-26-group-6-parsing-model-robustness-design.md`)
- `Editor/Parsing/PickleDocumentModel.cs` (`PickleStep`, `PickleDocString`)
- `Editor/Discovery/ArgumentExtractor.cs` (`Extract`'s trailing-parameter check)
- `docs/adr/0018-data-table-conversion.md`, `docs/adr/0022-automatic-data-table-binding.md` (the
  precedent for additive trailing-parameter binding)
