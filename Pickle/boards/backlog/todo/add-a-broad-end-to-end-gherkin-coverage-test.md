---
title: Add a broad end-to-end Gherkin coverage test
reporter: Ruben Hamers
priority: medium
---

## Behaviour

Flagged as a non-blocking coverage-expansion recommendation during the final whole-branch
review. Nothing end-to-end currently exercises `Eventually` + hooks + `Background` + tags +
tables + doc strings + cross-class DI + multiple features in one assembly, all together.
`GoldPickup.feature` (sync + multi-frame) and the Sphere Demo sample (real Canvas/Button,
spawn + rotate) each cover part of this, but neither is the full combination.

## Open Questions
