---
title: Add HTML and Cucumber Messages report formats
reporter: Ruben Hamers
labels:
    - group-5-reporting-and-execution-visibility
priority: low
links:
    - type: depends-on
      card: report-pending-skipped-and-undefined-step-statuses
---

## Behaviour

**Checked directly against the current code:** `Editor/Reporting` only produces a plain-text
pretty report (`PrettyReportWriter`) alongside Unity's own NUnit XML (which already covers CI
result parsing). Cucumber-JVM/JS/Ruby can emit html, json, junit, and the standard `messages`
format; Reqnroll gained HTML/Cucumber Messages formatters in v3+, and SpecFlow's LivingDoc builds
on that.

This was explicitly called out as **out of scope for Phase 1** in the original Phase 1 design
spec's "Non-goals" - NUnit XML already covers CI integration, which was the stated priority. A
Cucumber Messages formatter specifically would be the highest-value addition if this is picked
up later, since it unlocks the existing ecosystem of Cucumber report/living-doc tooling instead
of requiring something Pickle-specific.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Given this was already deferred once as a Phase 1 non-goal, should this card stay low priority
  indefinitely, or is there a concrete reporting need (e.g. a living-doc view for non-technical
  stakeholders) that would move it up?
