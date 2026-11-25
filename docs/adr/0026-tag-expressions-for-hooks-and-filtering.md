# 0026. Tag expressions for hooks and CI scenario filtering

**Status:** Accepted
**Date:** 2026-11-25

## Context

Tag-scoped hooks (ADR 0014) match an OR-list of exact, case-sensitive tags - a hook fires if the
scenario has *any* of the listed tags. Cucumber's tag expressions support full boolean combinators:
`@a and @b`, `@a or @b`, `not @c`, and parenthesised groups. ADR 0014 explicitly deferred this:
"AND/NOT can be added later as a separate overload." This is that later.

Tag-based test filtering had the same limitation: tags become NUnit categories
(`GherkinSuiteAttribute`), so Unity's own category filter works, but there was no way to express
"tagged `@smoke` but not `@slow`" as a single filter the way a Cucumber tag expression would.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24). Settled directly
with the reporter: tag expressions are needed for **both** hook scoping and scenario filtering, and
filtering is **CI/CLI-only** for now - no Feature File Browser or Test Runner UI integration (that
is its own, separately tracked card, created while scoping this work rather than folded in here).

## Decision

A single grammar, `TagExpression` (`Editor/Execution/TagExpression.cs`), used by two independent
consumers:

- **Hooks:** every tag-scoped attribute (`[BeforeScenario]`/`[AfterScenario]`/`[BeforeStep]`/
  `[AfterStep]`/`[BeforeFeature]`/`[AfterFeature]`) gains a settable `Expression` property,
  alongside the existing `params string[] tags` OR-shortcut (unchanged). `HookEntry` compiles a
  non-null `Expression` *eagerly*, at scan time, into a `CompiledExpression` field set once at
  construction - it stays a `readonly struct`, nothing mutates it after it's added to a list.
  `Matches` checks `CompiledExpression` first when present, otherwise falls back to the existing
  OR-over-`Tags` check unchanged. A hook attribute with both a non-empty `Tags` list and a non-null
  `Expression` is logged (`Debug.LogError`) and never registered - the same "recorded, not thrown,
  one bad definition can't abort the whole scan" precedent ADR 0015 already established for a
  malformed `[ParameterType]`. A malformed `Expression` string is handled identically.
- **Filtering:** a new static `PickleTagFilter`, with a settable `Expression` (defaulting lazily to
  the `PICKLE_TAG_FILTER` environment variable) and an internal `Matches(tags)`, consulted once per
  scenario in `GherkinSuiteAttribute.BuildFeatureSuite`'s scenario loop. A non-matching scenario is
  excluded from the generated fixture entirely - never added to the suite or to
  `run.ScenarioTestNames` - the same way Cucumber's own `--tags` CLI flag makes a non-matching
  scenario simply not collected, not `[Ignore]`d or shown greyed-out.

`TagExpression.Parse` is a small recursive-descent parser over Cucumber's own precedence
(`or` < `and` < `not` < parens/tag): keywords are matched case-insensitively; tag literals stay
case-sensitive, unchanged from ADR 0014. Malformed input throws `PickleTagExpressionException`
naming the expression.

## Consequences

- Existing tag-scoped hooks with no `Expression` are unaffected - the OR-over-`Tags` check is
  byte-for-byte unchanged.
- Filtering is **CI/CLI-only** in this change: no Editor UI. That work is tracked separately as
  `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` - deliberately deferred, not
  rejected.
- A scenario `PickleTagFilter` excludes is invisible, not skipped-and-shown: it never reaches the
  Unity Test Runner tree at all. A feature where every scenario is filtered out produces an empty
  suite, and `[BeforeFeature]`/`[AfterFeature]` correctly never fire for it.
- A `Tags`+`Expression` conflict on the same hook attribute is never silently resolved by picking
  one - it is logged and the hook is skipped outright, so a typo'd "upgrade" from `Tags` to
  `Expression` is visible rather than silently keeping the old behavior.

## References

- `docs/superpowers/plans/2026-11-24-group-4-hook-system.md`
- `docs/superpowers/specs/2026-11-24-group-4-hook-system-design.md`
- Board cards: `Pickle/boards/backlog/done/support-tag-expressions-for-hooks-and-filters.md`,
  `Pickle/boards/backlog/todo/expose-tag-expressions-in-the-feature-file-browser-test-runner-ui.md`
- `Editor/Execution/TagExpression.cs`, `Editor/Execution/PickleTagFilter.cs`,
  `Editor/Execution/HookRegistry.cs` (`Expression`, `CompiledExpression`),
  `Editor/Execution/GherkinSuiteAttribute.cs` (`BuildFeatureSuite`)
