# CoreCLR Support Tracking

A living tracking document for Pickle's compatibility with Unity's CoreCLR scripting runtime
(replacing Mono). Add a topic whenever a new CoreCLR-related concern, finding, or decision comes
up - this doc is meant to accumulate over time, not be rewritten each time.

## Source

[Path to CoreCLR: 2026 Upgrade Guide](https://discussions.unity.com/t/path-to-coreclr-2026-upgrade-guide/1714279)
(Unity Discussions, staff post, first published 2026-03-26).

**Caveat:** this is a living, staff-edited post for an alpha feature. It is internally
inconsistent about whether the runtime cutover and .NET 10 toolchain land in Unity 6.8 or 7.0, and
the recommended fix mechanisms it names (`[AutoStaticsCleanup]`, `[BeforeCodeUnloading]`,
`[AfterCodeReloadSerialization]`) are not yet available to test against. Treat every entry below as
provisional until there is a real CoreCLR Editor build to verify against.

## Why this matters for Pickle

The single biggest change: Unity no longer fully unloads and reloads the managed code space on a
script recompile or on entering/exiting Play Mode. Quoting the guide: *"Unity no longer unloads and
reloads the entire managed code space when applying code changes... This means that static
variables are no longer automatically reset."* It adds: *"If the static variables hold references
to types defined in assemblies that have been modified, this can also block those assemblies from
being unloaded."*

`ARCHITECTURE.md` currently states the opposite assumption as a design decision: *"Unity rebuilds
the domain on every recompile, which is the natural invalidation point."* That assumption needs
revisiting once CoreCLR is real.

## Tracked topics

### 1. `PickleFeatureRun.Cache` may block assembly unload (Open)

**Where:** `Editor/Execution/GherkinSuiteAttribute.cs:205` - a `static Dictionary<Assembly,
StepAndHookRegistries>`, holding `MethodInfo`s and `Assembly` references, explicitly designed to
live "for the lifetime of the domain."

**Risk:** under the new reload model this cache would not just go stale after editing a step
method - per the guide, holding live references into a modified assembly can actively block that
assembly from unloading at all.

**Status:** not yet mitigated. No fix made - CoreCLR is not yet available to verify a fix against,
and the guide's own recommended mechanism (lifecycle attributes like `[BeforeCodeUnloading]`) may
still change before it ships.

### 2. `PrettyReportCallbacks`'s `[InitializeOnLoad]` static constructor may run off the main thread (Open)

**Where:** `Editor/Reporting/PrettyReportCallbacks.cs:14` - its static constructor calls
`ScriptableObject.CreateInstance<TestRunnerApi>()`, a main-thread-only Unity API.

**Risk:** the guide states static constructor timing changes from "first JITted" to "first used,"
and warns explicitly: *"static constructors which were previously called on the main thread being
called on background threads instead."* If this one fires off the main thread under CoreCLR, the
`CreateInstance` call would likely throw.

**Status:** not yet mitigated.

### 3. `ScenarioRunner`'s pending-cleanup statics could capture stale state across a mid-run recompile (Open, lower severity)

**Where:** `Editor/Execution/ScenarioRunner.cs:48-52` - `s_PendingCleanup` (a `Func<IEnumerator>`
closure) and `s_PendingOwner`.

**Risk:** these are normally cleared synchronously within one run. A recompile happening
*mid-scenario* could leave a stale closure sitting in a static field, capturing types from an
assembly that's since changed, with nothing to reset it automatically.

**Status:** not yet mitigated; narrower edge case than #1 and #2.

## Confirmed non-issues (verified directly against the current codebase)

- Pickle never calls `AppDomain.CurrentDomain.GetAssemblies()` (the guide calls this "not
  recommended" under CoreCLR) - `FeatureFileLocator` uses `UnityEditor.Compilation.CompilationPipeline`
  instead, a Unity-maintained API not affected by this change.
- Pickle never touches `Assembly.Location` (which the guide says returns `""` under CoreCLR).
- The guide states explicitly: *"this does not affect access to private members via Reflection
  APIs"* - directly validating Pickle's use of `BindingFlags.NonPublic` for step/hook methods.
- `Reflection.Emit`/`AssemblyBuilder` only appears in test-only code (`StepRegistryTests.cs`'s
  dynamic-type helper), running in the Editor's JIT context - the guide's Reflection.Emit warning is
  specifically about IL2CPP (AOT).
- No class in Pickle re-implements an interface its base class already implements without
  re-listing it, so the Mono-vs-CoreCLR interface-dispatch-order change doesn't apply.
- Pickle's asmdefs already use `overrideReferences: true` with explicit `precompiledReferences`
  everywhere.

## Open questions / to verify later

- Whether the vendored `Plugins/Gherkin.dll` and `Plugins/CucumberExpressions.dll` target a TFM the
  guide's ".NET Standard 2.1 or it may break" warning would actually catch - confirmed portable
  managed assemblies with no native P/Invoke, but their exact TFM hasn't been checked.
- The content of the linked "Asmdefs that don't check 'Override References' are ticking time
  bombs" thread - not read yet; only the title is known.
