---
title: Add Architecture Decision Records (ADRs)
reporter: Ruben Hamers
priority: low
---

## Behaviour

Requested by Ruben: a lot of real decisions have accumulated across this project's history -
both in `docs/ARCHITECTURE.md`/`docs/CORECLR_SUPPORT.md` as prose, and scattered across
individual `done` board cards (why the registry scanner stays generic, why `[PickleDisabled]`
needs a mandatory reason, why a shared helper is composition rather than a base class, why
every change gets verified against both Mono and CoreCLR, why Pickle vendors and fully
exploits its upstream parser libraries, and more). None of that was recorded anywhere as a
standalone, append-only decision record with its context, the alternatives actually
considered, and its cost - only as design-doc prose (which can get rewritten) or buried in a
closed card's own narrative.

## Progress

**2026-11-17:** **Done**, PR [#11](https://github.com/HamerSoft/Pickle/pull/11) on branch
`docs/architecture-decision-records`. Read `README.md`, all three `docs/*.md` files, every
card in `Pickle/boards/backlog/done/`, and this session's own memory file, then wrote 14 ADRs
into a new `docs/adr/` directory (standard Context/Decision/Consequences format, each with a
`References` section pointing back to its source card/spec/commit), plus an index at
`docs/adr/README.md`. Cross-referenced from `README.md`'s `## Documentation` list and from
`docs/ARCHITECTURE.md`'s `## Key design decisions` section.

Covers: Mono/CoreCLR dual-runtime support and the "always verify both" testing policy;
vendoring upstream libraries and using their full capability (including this session's own
`CucumberExpressionGenerator` discovery as a worked example); the core Phase-1 architecture
choices (real NUnit objects, the single coroutine pump, scenario-scoped DI, the flattened
document model, isolating a bad feature file to one failing test, asmdef-enforced Editor-only
exclusion); the registry-scoping/step-disabling design (`[PickleIgnore]`/`[PickleDisabled]`);
composition over inheritance for shared scan logic; threading failure detail through
`Exception.Message` once instead of per reporting surface; UI Toolkit-only Editor windows; and
never hand-authoring `.meta` files.

A full summary of candidate ADRs was presented for review before any file was written. Two
initially included - a fresh-reviewer-before-merge policy and ledgering every deliberate
scope-cut - were dropped after Ruben scoped ADRs to decisions about Pickle itself, not about
how the work gets done. `docs/adr/README.md` now states that scope explicitly, so a future
contributor finds the same answer without needing to ask.

## Open Questions

- ~~Where do ADRs live, and what format?~~ `docs/adr/0001-<slug>.md`, numbered, never
  renumbered or deleted (a superseded decision gets a new ADR that supersedes it); standard
  four-part format (Context/Decision/Consequences/References).
- ~~Do ADRs replace `docs/ARCHITECTURE.md`'s existing "Key design decisions" prose, or
  coexist with it?~~ Coexist - `ARCHITECTURE.md` stays the living, prose quick-reference;
  `docs/adr/` is the append-only record of *why*, cross-linked from it.
- ~~Should process decisions (review-before-merge, scope-cut ledgering) count as ADRs at
  all?~~ No - Ruben scoped ADRs to decisions directly about Pickle itself; both were dropped
  and the index now states that scope explicitly for future additions.
