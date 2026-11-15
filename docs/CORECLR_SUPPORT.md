# CoreCLR Support Tracking

A living tracking document for Pickle's compatibility with Unity's CoreCLR scripting runtime
(replacing Mono). Add a topic whenever a new CoreCLR-related concern, finding, or decision comes
up - this doc is meant to accumulate over time, not be rewritten each time.

## Source

[Path to CoreCLR: 2026 Upgrade Guide](https://discussions.unity.com/t/path-to-coreclr-2026-upgrade-guide/1714279)
(Unity Discussions, staff post, first published 2026-03-26).

**Caveat:** this is a living, staff-edited post for an alpha feature, and it is already out of
date in at least one concrete way: the lifecycle-attribute names it gives
(`[AutoStaticsCleanup]`, `[BeforeCodeUnloading]`, `[AfterCodeReloadSerialization]`) are not what
actually shipped in the first real CoreCLR alpha (`7000.0.0a12`, verified 2026-11-15 - see
"Real lifecycle API" below). Treat anything in this doc not marked "verified against
`7000.0.0a12`" as still provisional.

## Why this matters for Pickle

The single biggest change: Unity no longer fully unloads and reloads the managed code space on a
script recompile or on entering/exiting Play Mode. Quoting the guide: *"Unity no longer unloads and
reloads the entire managed code space when applying code changes... This means that static
variables are no longer automatically reset."* It adds: *"If the static variables hold references
to types defined in assemblies that have been modified, this can also block those assemblies from
being unloaded."*

The codebase used to assume the opposite - `PickleFeatureRun`'s own class doc said "Unity rebuilds
the domain on every recompile, which is the natural invalidation point," and `ARCHITECTURE.md`
repeated the same assumption. Both have been corrected (see topic #1 below).

## Real lifecycle API (verified against Unity `7000.0.0a12`)

The guide's provisional attribute names did not ship as written. The real namespace is
`Unity.Scripting.LifecycleManagement`, confirmed from that build's own XML docs:

| Guide's provisional name | What actually shipped in `7000.0.0a12` |
|---|---|
| `[AutoStaticsCleanup]` | `AutoStaticsCleanupAttribute` (same name, but a *different, narrower* feature - see below) |
| `[BeforeCodeUnloading]` | `OnCodeUnloadingAttribute` |
| `[AfterCodeReloadSerialization]` | `OnCodeInitializingAttribute` |
| (not named by the guide) | `ClearCacheBetweenCodeLoadsAttribute`, `OnAssemblyLoadedAttribute`, `OnAssemblyUnloadingAttribute`, `OnCodeDeinitializingAttribute`, `OnCodeLoadedAttribute`, `NoAutoStaticsCleanupAttribute` |

**`AutoStaticsCleanupAttribute`/`NoAutoStaticsCleanupAttribute` are not the right tool for "my
cache needs to survive a recompile."** They're about a different, older, narrower feature: the
Editor's "Enter Play Mode Options -> Reload Domain: OFF" checkbox, which only matters when
entering/exiting Play Mode with that option enabled - most projects never touch it. A staff
forum comment ("readonly static collections are `Clear`ed, other static fields reset to their
initializer value") describes what that attribute does *in that Play-Mode context*, not a
blanket free reset for an ordinary script recompile.

**`ClearCacheBetweenCodeLoadsAttribute` is the one that actually replaces "the domain reload used
to invalidate my cache for me"** for an ordinary recompile, regardless of Play Mode. This is what
topics #1 and #3 below use.

**Undocumented constraint found by using it:** a method decorated `[ClearCacheBetweenCodeLoads]`
must live in a `partial` class/struct (enforced by analyzer rule `UAC0031`), even with no other
part declared anywhere. Harmless to add unconditionally - `partial` is a no-op on Mono, where the
attribute doesn't exist at all.

The real scripting define for gating any Unity-7-only code, confirmed from an actual `.rsp`
compiler response file: `UNITY_7000_0_OR_NEWER`.

## Tracked topics

### 1. `PickleFeatureRun.Cache` may block assembly unload (Fixed)

**Where:** `Editor/Execution/GherkinSuiteAttribute.cs` - a `static Dictionary<Assembly,
StepAndHookRegistries>`, holding `MethodInfo`s and `Assembly` references.

**Risk:** under the new reload model this cache would not just go stale after editing a step
method - per the guide, holding live references into a modified assembly can actively block that
assembly from unloading at all.

**Fix (commit `4c2ff16`):** a `#if UNITY_7000_0_OR_NEWER`-gated `ClearCacheOnCodeReload()` method,
decorated `[ClearCacheBetweenCodeLoads]`, clears `Cache` under `CacheLock`. `PickleFeatureRun`
is now `sealed partial class` to satisfy that attribute's `partial` requirement. Verified against
both Unity `2022.3.16f1` (unaffected - the code doesn't exist there) and `7000.0.0a12` (a
reflection-based regression test invokes the method directly and confirms the cache empties).

### 2. `PrettyReportCallbacks`'s `[InitializeOnLoad]` static constructor may run off the main thread (Fixed)

**Where:** `Editor/Reporting/PrettyReportCallbacks.cs` - its static constructor called
`ScriptableObject.CreateInstance<TestRunnerApi>()`, a main-thread-only Unity API.

**Risk:** the guide states static constructor timing changes from "first JITted" to "first used,"
and warns explicitly: *"static constructors which were previously called on the main thread being
called on background threads instead."* If this one fires off the main thread under CoreCLR, the
`CreateInstance` call would likely throw.

**Empirical note:** tested against `7000.0.0a12` directly - the static constructor did *not* run
off the main thread there (a clean EditMode run, zero exceptions). That's not a guarantee for
future stable releases, and the guide's own risk is real, so the defensive fix was applied anyway.

**Fix (commit `64a612e`, revised after review):** the first version deferred the
`CreateInstance<TestRunnerApi>()` + `RegisterCallbacks` call via `EditorApplication.delayCall`
from the static constructor - final review correctly flagged that `delayCall +=` is itself a
non-atomic static-field mutation, so if the constructor really did run off-thread, that line
wasn't safe either, and the one-tick delay's interaction with Play Mode's own reloads was never
exercised. Replaced with `[InitializeOnLoadMethod]` instead: Unity invokes it directly, on the
main thread, once per domain load (including Play Mode's reloads) - no static constructor
timing involved at all, no deferred-callback race. `[InitializeOnLoad]` is no longer needed on
the class and was removed. Verified: full EditMode *and* PlayMode suites green on both installs
(EditMode 166/166 on `2022.3.16f1`, 168/168 on `7000.0.0a12`; PlayMode 6/6 and 4/4), and
`Logs/pickle-report.txt` confirmed freshly written after a real EditMode run on both installs.

### 3. `ScenarioRunner`'s pending-cleanup statics could capture stale state across a mid-run recompile (Fixed)

**Where:** `Editor/Execution/ScenarioRunner.cs` - `_pendingCleanup` (a `Func<IEnumerator>`
closure) and `_pendingOwner`.

**Risk:** these are normally cleared synchronously within one run. A recompile happening
*mid-scenario* could leave a stale closure sitting in a static field, capturing types from an
assembly that's since changed, with nothing to reset it automatically.

**Fix (commit `d5858d2`):** same mechanism as topic #1 - a `#if UNITY_7000_0_OR_NEWER`-gated
`ClearPendingCleanupOnCodeReload()` method, decorated `[ClearCacheBetweenCodeLoads]`, nulls both
fields. `ScenarioRunner` is now `static partial class`. Verified against both installs (a
regression test abandons a scenario, invokes the clear method directly, then confirms
`RunPendingCleanup()` becomes a no-op).

### 4. Vendored DLL target-framework compatibility (Resolved - non-issue)

**Where:** `Plugins/Gherkin.dll`, `Plugins/CucumberExpressions.dll`.

The guide warns precompiled assemblies targeting a TFM other than .NET Standard 2.1 may break.
Both DLLs were confirmed (via `strings`) to target **.NET Standard 2.0** - a strict subset of
2.1, so safer than the threshold the guide names, not riskier. Confirmed empirically too: both
link and run correctly in a full 168/168 pass against `7000.0.0a12`.

### 5. "Override References" forum thread (Resolved - unrelated to CoreCLR)

Read in full:
https://discussions.unity.com/t/asmdefs-that-dont-check-override-references-are-ticking-time-bombs/1722680

It's a general asmdef/csproj reference-resolution footgun, **unrelated to CoreCLR**: an asmdef
with Override References unchecked gets auto-compiled against every other auto-referenced
asmdef/DLL in the project, which caused a real `CS0234` name collision between an internal
`UnityUtil` class in Unity IAP and a user's own `UnityUtil` type. Most of Pickle's own asmdefs
(`Editor.asmdef`, `Tests.PlayMode.asmdef`, the Samples asmdef) already use the configuration the
thread recommends (`overrideReferences: true` + explicit `precompiledReferences`) - **except
`Tests.Editor.asmdef`, which has `overrideReferences: false`** (correcting an earlier, inaccurate
"everywhere" claim in this doc). That one's exposure is low (it's a test-only assembly, not
shipped), but it's the actual gap if this is ever revisited. If anything the risk runs the other
way for the shipped package: a *consumer* project that doesn't override references could
auto-pick-up Pickle's vendored `Gherkin.dll`/`CucumberExpressions.dll`.

## Confirmed non-issues (verified directly against the current codebase)

- Pickle never calls `AppDomain.CurrentDomain.GetAssemblies()` (the guide calls this "not
  recommended" under CoreCLR) - `FeatureFileLocator` uses `UnityEditor.Compilation.CompilationPipeline`
  instead, a Unity-maintained API not affected by this change.
- Pickle never touches `Assembly.Location` (which the guide says returns `""` under CoreCLR).
- The guide states explicitly: *"this does not affect access to private members via Reflection
  APIs"* - directly validating Pickle's use of `BindingFlags.NonPublic` for step/hook methods.
- `Reflection.Emit`/`AssemblyBuilder` only appears in test-only code (dynamic-type helpers in
  `StepRegistryTests.cs`, `AssemblyScanningTests.cs`, `PickleFeatureRunTests.cs`), running in the
  Editor's JIT context - the guide's Reflection.Emit warning is specifically about IL2CPP (AOT).
- No class in Pickle re-implements an interface its base class already implements without
  re-listing it, so the Mono-vs-CoreCLR interface-dispatch-order change doesn't apply.
- `Editor.asmdef`, `Tests.PlayMode.asmdef`, and the Samples asmdef use `overrideReferences: true`
  with explicit `precompiledReferences`; `Tests.Editor.asmdef` does not (see topic #5).
- Both real compile breaks found this session (`EndNameEditAction`/`int` in
  `FeatureFileAssetCreator.cs`, and the `partial`-class requirement for
  `[ClearCacheBetweenCodeLoads]`) were genuine Unity-7-only API changes, not CoreCLR runtime
  behavior differences - they'd affect any Unity-7 project regardless of scripting backend.

All five tracked topics are now resolved. Future CoreCLR findings should be added as new numbered
topics here, same as before.
