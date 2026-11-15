---
title: 'CoreCLR: verify vendored DLL target framework compatibility'
reporter: Ruben Hamers
priority: low
---

## Behaviour

Tracked in `docs/CORECLR_SUPPORT.md`, open question. Unity's CoreCLR guide warns:
"Precompiled assemblies targeting a TFM other than .NET Standard 2.1 may break in Unity
6.8." `Plugins/Gherkin.dll` and `Plugins/CucumberExpressions.dll` are confirmed portable
managed assemblies with no native P/Invoke (checked via `file`), but their exact target
framework moniker hasn't been checked against this warning.

## Progress

**2026-11-15:** Verified against a real CoreCLR editor (Unity `7000.0.0a12`, project
`~/Projects/Unity/Pickle7Plus`). `strings` on both DLLs confirms **.NET Standard 2.0** -
a strict subset of the 2.1 the guide's warning is about, so this is safer than the
threshold it names, not riskier. Also confirmed empirically: both DLLs link and run
correctly in a full 166/166 EditMode pass under `7000.0.0a12`. Resolved - no code
change needed. See `docs/superpowers/plans/2026-11-15-coreclr-support.md` (Task 5/6).

## Open Questions

- ~~What TFM were Gherkin.dll/CucumberExpressions.dll actually built against?~~ Answered above.
