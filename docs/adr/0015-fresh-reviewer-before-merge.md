# 0015. Require a fresh, most-capable-model whole-branch review before merge

**Status:** Accepted
**Date:** 2026-11-05 (recurring on every branch since)

## Context

An implementer reviewing their own finished work shares the same blind spots that produced it
in the first place - the same author, looking at the same diff, tends to re-confirm the
choices they already made rather than find what's actually wrong. Across this project's
history, every merged branch has gone through a review step before being considered done:
Phase 1 (14 tasks plus a whole-branch review and two fix rounds), the registry-scoping work (a
fresh opus review found four Important issues the implementer's own pass had missed), the
broad end-to-end coverage work (an order-dependent test and a vacuously-true assertion, both
caught only by review), and the missing-step-snippet work (an escaping bug that would have
broken the pasted stub for any step text with parentheses or a slash, plus two uncommitted
`.meta` files).

## Decision

Before a branch is considered finished, a fresh reviewer - a new context with no stake in the
implementation, run on the most capable available model - reviews the whole branch's diff
against its plan/spec, not just the latest commit. The reviewer's findings are triaged by
actual severity and effect on a reasonable user, not by whether the spec happened to name the
exact input that triggers them; Critical/Important findings get fixed in one pass (each
verified by its own failing-then-passing test), Minor findings are recorded and deferred, not
silently fixed or silently dropped.

## Consequences

- Every merged branch in this project's history has had at least one real, non-trivial finding
  caught only by this step - it is not a formality.
- Review costs a full fresh pass over the diff (and ideally re-verification of edge cases
  empirically, not just by reading), which is real time/cost spent before merge, in exchange for
  catching exactly the class of bug the implementer is structurally worst-positioned to see.
- The implementer still owns the fix pass and the final merge decision - review is a gate, not
  a handoff to someone else's judgment.

## References

- Done cards: `merge-pr-1-into-main.md`, `guard-against-shared-registry-leaking-test-only-fixtures.md`,
  `add-a-broad-end-to-end-gherkin-coverage-test.md`, `suggest-a-step-definition-snippet-for-a-missing-step.md`.
