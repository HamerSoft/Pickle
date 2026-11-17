# 0016. Record every deliberate scope-cut as an explicit ruling with its cost-if-wrong

**Status:** Accepted
**Date:** 2026-11-15 (formalized 2026-11-17)

## Context

Implementation work regularly surfaces a fork that isn't really ambiguous but also isn't
written down anywhere: a reviewer's suggestion that's a reasonable idea but genuinely outside
what the current card/spec committed to; a plan step that turns out to be technically
infeasible in the actual environment (e.g. a worktree plan colliding with Unity's
fixed-path embedded-package requirement); a Review Focus line that asserts behavior opposite to
what was actually, intentionally implemented. Silently doing the extra work, or silently
skipping the suggestion, both lose the reasoning behind the choice - a future reader (or a
future review) can't tell "considered and rejected" from "never noticed."

## Decision

Every such deliberate deviation is written down at the point it's decided, as a ruling with
three parts: what was decided, why, and what it costs if the decision turns out to be wrong.
This happens in whatever record is already tracking the work (a card's "Open Questions"/
"Progress" section, an implementation ledger) rather than only living in a commit message or a
chat transcript that won't travel with the code.

## Consequences

- A later reader can tell the difference between "this was never considered" and "this was
  considered and deliberately set aside, for this reason" - without needing the original
  conversation.
- A ruling that turns out wrong is cheap to find and revisit, because its cost was already
  named up front, not rediscovered from scratch when the gap finally bites.
- This is a process decision about how work gets recorded, not about the software's own
  architecture - it belongs here because it's a decision the team actually made and keeps
  acting on, even though it doesn't change any shipped code by itself.

## References

- Done card: `guard-against-shared-registry-leaking-test-only-fixtures.md` - "Ruled to keep the
  behavior... documented the caveat" is the clearest early instance.
- `docs/superpowers/plans/2026-11-17-missing-step-snippet.md` and its ledger - the worktree
  ruling and the data-table/doc-string scope-cut ruling.
