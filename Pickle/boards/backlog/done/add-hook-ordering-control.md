---
title: Add hook ordering control
reporter: Ruben Hamers
labels:
    - group-4-hook-system
priority: medium
links:
    - type: relates-to
      card: support-tag-expressions-for-hooks-and-filters
---

## Behaviour

**Checked directly against the current code:** `HookRegistry` has no `Order` property on any
hook attribute - multiple hooks of the same type (e.g. two `[BeforeScenario]` methods in
different classes) run in whatever order the assembly scan happens to return them. Cucumber-JVM
supports an explicit `order=` on hook annotations; Reqnroll has `Order` on its hook attributes.

This is a real pitfall once a project accumulates more than one hook class - there's currently no
way to guarantee, say, a logging hook runs before a state-seeding hook, other than accidentally
relying on scan order.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does ordering need to be per-hook-type (all `[BeforeScenario]`s ordered amongst themselves) or
  also need to interact with the tag-scoped/feature-scoped/step-level hook tiers added in ADRs
  0014/0016/0017?
