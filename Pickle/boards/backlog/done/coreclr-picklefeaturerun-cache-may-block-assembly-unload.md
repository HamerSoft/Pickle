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

## Progress

**2026-11-15:** Now testable - verified against a real CoreCLR editor (Unity
`7000.0.0a12`, project `~/Projects/Unity/Pickle7Plus`). The guide's provisional
`[BeforeCodeUnloading]` did not ship under that name; the real shipped mechanism
(`Unity.Scripting.LifecycleManagement` namespace) is `[ClearCacheBetweenCodeLoads]` -
confirmed from that build's own XML docs. **Fixed** in commit `4c2ff16` on branch `feat/core-clr-support`: a `#if UNITY_7000_0_OR_NEWER`-gated
`ClearCacheOnCodeReload()` method, decorated `[ClearCacheBetweenCodeLoads]`, clearing `Cache`
under `CacheLock`. One extra wrinkle found along the way: the attribute requires its containing
class to be `partial` (analyzer `UAC0031`, undocumented in the XML summary) - `PickleFeatureRun`
is now `sealed partial class`. Verified against both Unity installs: 2022.3.16f1 (unaffected -
the new code doesn't exist there) and `7000.0.0a12` (new regression test passes). See
`docs/superpowers/plans/2026-11-15-coreclr-support.md` (Task 2).

## Open Questions

- ~~Does CoreCLR actually ship for this project's Unity version before this becomes testable?~~ Yes - a real `7000.0.0a12` alpha is available now.
- ~~Will `[BeforeCodeUnloading]`-style lifecycle attributes be the final API, or will they change before 6.8/7.0 ships?~~ They already changed name once (see above) - still an alpha, so treat the current names as provisional too.
