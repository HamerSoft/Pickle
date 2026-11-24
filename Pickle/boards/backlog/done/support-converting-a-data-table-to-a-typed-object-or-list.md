---
title: Support converting a step's data table to a typed object or list
reporter: Ruben Hamers
priority: medium
links:
    - type: relates-to
      card: support-registering-custom-cucumber-expression-parameter-types
---

## Behaviour

**Checked directly against the current code:** `PickleDataTable` (`Editor/Parsing/PickleDocumentModel.cs`)
is just `IReadOnlyList<IReadOnlyList<string>>` of rows (header row included). `ArgumentExtractor.Extract`
(`Editor/Discovery/ArgumentExtractor.cs`) passes it straight through, unconverted, as the trailing
parameter when a step method's last parameter is typed `PickleDataTable` - there is no conversion step
anywhere in the pipeline. Every step that wants typed rows (e.g. a list of `InventoryItem`, or a single
settings object keyed by a two-column table) hand-rolls its own row-by-row parsing and type coercion,
duplicated across the suite.

Real Cucumber Expressions tooling solves this with typed table conversion - Cucumber's
`DataTable.asList<T>()`/`asMap()`, Reqnroll's `StepArgumentTransformation`/table conversion attributes -
turning `| name | qty |` rows directly into `List<InventoryItem>` or a single mapped object, inferred
from column headers matching property names.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-17): this was flagged as
one of the top crucial gaps, with the smallest architecture impact of the three - it can likely build on
the per-cell converter plumbing `[ParameterType]`/`ParameterTypes.Register<T>` (the card this one relates
to) already introduced, rather than needing a new registry tier.

## Open Questions

- `ToList<T>()`/`ToDictionary` convenience methods on `PickleDataTable` itself, or a separate
  `DataTableConverter` type (mirroring how `ArgumentExtractor` is separate from `StepPatternCompiler`)?
- Column→property mapping: match header text to property names (case-insensitive, maybe
  underscore/space-insensitive), or require an explicit attribute (e.g. `[TableColumn("qty")]`) when they
  don't line up?
- Per-cell type coercion: reuse the registered custom parameter-type converters from
  `StepPatternCompiler.TryGetConverter` for individual cell values (so a `{color}`-style converter also
  works inside a table cell), or keep this independent with its own `Convert.ChangeType`-only coercion?
- Single-object ("vertical", two-column key/value) tables vs. multi-row ("horizontal") tables to a
  `List<T>` - one API covering both, or two distinct conversion methods?
