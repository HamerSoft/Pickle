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
card in `Pickle/boards/backlog/done/`, and this session's own memory file, then wrote ADRs
into a new `docs/adr/` directory (standard Context/Decision/Consequences format, each with a
`References` section pointing back to its source card/spec/commit), plus an index at
`docs/adr/README.md`. Cross-referenced from `README.md`'s `## Documentation` list and from
`docs/ARCHITECTURE.md`'s `## Key design decisions` section.

Covers: Mono/CoreCLR dual-runtime support and the "always verify both" testing policy;
vendoring upstream libraries and using their full capability (including this session's own
`CucumberExpressionGenerator` discovery as a worked example); the core Phase-1 architecture
choices (real NUnit objects, the single coroutine runner, scenario-scoped DI, the flattened
document model, isolating a bad feature file to one failing test, asmdef-enforced Editor-only
exclusion); the registry-scoping/step-disabling design (`[PickleIgnore]`/`[PickleDisabled]`);
composition over inheritance for shared scan logic; threading failure detail through
`Exception.Message` once instead of per reporting surface; and UI Toolkit-only Editor windows.

A full summary of candidate ADRs was presented for review before any file was written. Two
initially included - a fresh-reviewer-before-merge policy and ledgering every deliberate
scope-cut - were dropped after Ruben scoped ADRs to decisions about Pickle itself, not about
how the work gets done. `docs/adr/README.md` now states that scope explicitly, so a future
contributor finds the same answer without needing to ask.

**Review fixes (PR #11):** ADR 0014 ("never hand-author Unity `.meta` files") removed per
Ruben's review comment - it's a Unity-asset-handling convention, not a decision about Pickle's
own design. ADR 0004 renamed from "coroutine pump" to "coroutine runner" (file renamed to
`0004-single-coroutine-runner.md`) per Ruben's comment that "pump" reads as filler wording -
and, checking the actual code while fixing it, the real class has always been named
`CoroutineRunner`; `CoroutinePump` never existed. `docs/ARCHITECTURE.md` and
`docs/TEST_DISCOVERY.md` both still referenced the stale `CoroutinePump` name (and a
non-existent `Pump`/`MaxSynchronousIterations` member) from before this ADR work even started -
fixed those too while in the area, since an ADR citing code that doesn't exist defeats the
point of citing it.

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
