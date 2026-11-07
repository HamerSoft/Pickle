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

## Open Questions

- What TFM were Gherkin.dll/CucumberExpressions.dll actually built against?
