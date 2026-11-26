---
title: Attribute vendored DLLs in THIRDPARTY.md
reporter: Ruben Hamers
priority: low
---

## Behaviour

**Checked directly against the repo:** Pickle vendors `Gherkin.dll` (version 33.1.0, confirmed
from the DLL's version string) and `CucumberExpressions.dll` (version 20.1.0) to do its actual
Gherkin parsing and Cucumber Expression matching. `THIRDPARTY.md` currently lists only the
Neovim logo used by the Feature File Browser's nvim support - neither vendored DLL is attributed
there, despite ADR 0002 ("vendor and fully use upstream libraries") making them a core dependency.

Small, non-functional docs/compliance gap - found while comparing Pickle against the Gherkin spec
(gap analysis, 2026-11-24).

## Open Questions

- What license(s) do the upstream `cucumber/gherkin` and `cucumber/cucumber-expressions`
  projects ship under, and does `THIRDPARTY.md`'s existing format (as used for the Neovim logo)
  already fit attributing a vendored binary, or does it need a different entry style?
