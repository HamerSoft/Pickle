---
title: 'CoreCLR: PickleFeatureRun cache may block assembly unload'
reporter: Ruben Hamers
priority: medium
---

## Behaviour

Tracked in `docs/CORECLR_SUPPORT.md`, topic #1. `PickleFeatureRun.Cache`
(`Editor/Execution/GherkinSuiteAttribute.cs:205`) is a `static Dictionary<Assembly,
StepAndHookRegistries>` holding `MethodInfo`/`Assembly` references, designed around "Unity
rebuilds the domain on every recompile" as its invalidation point. Unity's CoreCLR upgrade
guide states domain reload no longer unloads/resets static state, and that a static field
holding references into a modified assembly can block that assembly from unloading at all.

No fix made yet - CoreCLR isn't available to verify a fix against, and the guide's own
recommended mechanisms (`[AutoStaticsCleanup]`, `[BeforeCodeUnloading]`) may still change.

## Open Questions

- Does CoreCLR actually ship for this project's Unity version before this becomes testable?
- Will `[BeforeCodeUnloading]`-style lifecycle attributes be the final API, or will they
  change before 6.8/7.0 ships?
