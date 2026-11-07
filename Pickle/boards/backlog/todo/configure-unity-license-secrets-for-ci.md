---
title: Configure Unity license secrets for CI
reporter: Ruben Hamers
priority: medium
---

## Behaviour

`.github/workflows/test.yml` (GameCI, packageMode) is wired up and triggers correctly on
PR opened/synchronize/reopened and push to main, but every run currently fails at license
activation - confirmed via a live run: "License activation strategy could not be determined."
Needs one of:
- `UNITY_LICENSE` + `UNITY_EMAIL` + `UNITY_PASSWORD` (free personal license, exported `.ulf`
  from Unity Hub -> Preferences -> Licenses), or
- `UNITY_SERIAL` + `UNITY_EMAIL` + `UNITY_PASSWORD` (Plus/Pro)

Ruben's plan: this resolves itself once the repo goes public and picks up the org's
credentials - not something to action manually unless that stalls.

## Open Questions
