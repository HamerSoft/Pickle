---
title: CoreCLR support - close the five open tracking-doc cards
date: 2026-11-15
reporter: Ruben Hamers
status: design
---

# CoreCLR support

## Intent and why

`docs/CORECLR_SUPPORT.md` has tracked five open, provisional CoreCLR-compatibility
concerns since before a real CoreCLR Editor build existed to test against. A new
project (`~/Projects/Unity/Pickle7Plus`, Unity `7000.0.0a12`, Pickle referenced via a
local `file:` path) now makes that testing possible. This spec covers verifying each
tracked topic against the real alpha and fixing whatever turns out to be real, in one
PR on branch `feat/core-clr-support`.

## Investigation findings (already gathered, not re-derived by the builder)

- **Real compile break (fixed, verified):** `Editor/Tooling/FeatureFileAssetCreator.cs`
  used `EndNameEditAction`/`int instanceId`, both error-level obsolete under Unity 7.
  Fixed to `AssetCreationEndAction`/`EntityId`, with `default(EntityId)` replacing the
  literal `0` (the `int`->`EntityId` implicit operator is itself obsolete). Verified:
  compiles and all 166 tests pass against `7000.0.0a12`.
- **Not a Pickle bug:** Pickle7Plus's own `Packages/manifest.json` needed a
  `"testables": ["com.hamersoft.pickle"]` entry for Pickle's `Editor.asmdef` (gated by
  `UNITY_INCLUDE_TESTS`) to be included in the build at all - a `file:`-referenced local
  package isn't automatically testable the way an embedded one is. Already fixed in that
  project; out of scope for this PR (different repo).
- **Vendored DLL TFM (resolves that card):** `Plugins/Gherkin.dll` and
  `Plugins/CucumberExpressions.dll` both target .NET Standard 2.0 (confirmed via
  `strings`), a strict subset of the 2.1 the guide's warning is about - and both
  link and run correctly in the verified `7000.0.0a12` run.
- **Override References thread (resolves that card):** read in full. It's a general
  asmdef/csproj reference-resolution footgun (an asmdef with Override References
  unchecked auto-references every auto-referenced DLL/asmdef in the project, which
  caused a real name collision with a Unity IAP internal type) - **unrelated to
  CoreCLR**. Pickle's own asmdefs already use the configuration the thread recommends.
  The risk if anything runs the other way (a consumer who doesn't override references
  could auto-pick-up Pickle's vendored DLLs) - worth a doc note, no code change.
- **Real shipped lifecycle API** (`Unity.Scripting.LifecycleManagement`, confirmed via
  `7000.0.0a12`'s own XML docs) differs from the names the guide itself uses:

  | Guide's provisional name | Actually shipped in 7000.0.0a12 |
  |---|---|
  | `[AutoStaticsCleanup]` | `AutoStaticsCleanupAttribute` (same name, but see below - different scope) |
  | `[BeforeCodeUnloading]` | `OnCodeUnloadingAttribute` |
  | `[AfterCodeReloadSerialization]` | `OnCodeInitializingAttribute` |
  | (not named by the guide) | `ClearCacheBetweenCodeLoadsAttribute`, `OnAssemblyLoadedAttribute`, `OnAssemblyUnloadingAttribute`, `OnCodeDeinitializingAttribute`, `OnCodeLoadedAttribute`, `NoAutoStaticsCleanupAttribute` |

  Critically, `AutoStaticsCleanupAttribute`/`NoAutoStaticsCleanupAttribute` are about a
  *different*, older, narrower feature (Enter Play Mode Options -> "Reload Domain: OFF"),
  not ordinary script recompilation. `ClearCacheBetweenCodeLoadsAttribute` is the one that
  actually replaces "the domain reload used to invalidate my cache for me" for an
  ordinary recompile - the scenario both open cache-related cards describe.
- The real scripting define for gating any Unity-7-only code, confirmed from an actual
  compile's `.rsp` file: `UNITY_7000_0_OR_NEWER`.

## Goals

- Every one of `docs/CORECLR_SUPPORT.md`'s five tracked topics gets closed out with a
  verified status (fixed, confirmed non-issue, or - if still genuinely unresolvable -
  an updated, accurate "why not yet").
- Any CoreCLR-only code change must not affect the still-current-production Unity
  2022.3/Mono build at all (compiles out entirely there).
- `docs/CORECLR_SUPPORT.md` and `docs/ARCHITECTURE.md` reflect what was actually
  verified, not what was guessed before a real build existed.
- The five `coreclr-*`/override-references board cards move to `done`.

## Non-goals

- No change to Pickle7Plus (the test project) as part of this PR - it's a separate repo.
- No attempt to make Pickle target CoreCLR *exclusively* - Unity 2022.3/Mono stays the
  primary supported target; CoreCLR support is additive.
- No speculative handling for lifecycle attribute names/behavior that might still change
  before Unity 7 ships stable - only what's verified against `7000.0.0a12` today.

## Decisions

- **`PickleFeatureRun.Cache`** (topic #1): add a `private static` parameterless method,
  `#if UNITY_7000_0_OR_NEWER`-gated, decorated `[ClearCacheBetweenCodeLoads]`, that clears
  the `Cache` dictionary under `CacheLock`. Also fix that class's own XML doc comment,
  which currently asserts "Unity rebuilds the domain on every recompile, which is the
  natural invalidation point" - the actual source of the stale assumption
  `CORECLR_SUPPORT.md` already flagged (not `ARCHITECTURE.md`, which states the same
  assumption more briefly in its own words).
- **`ScenarioRunner`'s `_pendingCleanup`/`_pendingOwner`** (topic #3): same shape - a
  `#if UNITY_7000_0_OR_NEWER`-gated `[ClearCacheBetweenCodeLoads]` method that nulls
  both fields.
- **`PrettyReportCallbacks`** (topic #2): move the `ScriptableObject.CreateInstance<TestRunnerApi>()`
  + `RegisterCallbacks` call out of the `[InitializeOnLoad]` static constructor into a
  method deferred via `EditorApplication.delayCall`, which Unity always runs on the main
  thread. This is universal (no `#if` needed) - it doesn't change behavior on Mono
  (the ctor already ran on the main thread there; delaying registration by one Editor
  tick is harmless), and it directly removes the off-main-thread risk on CoreCLR
  regardless of whether today's alpha happens to still run ctors on the main thread.
- **`docs/CORECLR_SUPPORT.md`**: rewrite the "Tracked topics" and "Open questions"
  sections to record what was verified, including the corrected attribute-name table
  and the AutoStaticsCleanup-vs-ClearCacheBetweenCodeLoads distinction, so a future
  reader doesn't have to re-derive it.
- **`docs/ARCHITECTURE.md`**: update the "for the lifetime of the domain" line (around
  the `PickleFeatureRun` bullet) to note the CoreCLR-era cache-clearing mechanism exists
  alongside it.

## What's left to the builder

- Exact wording of the updated `docs/CORECLR_SUPPORT.md` sections (the facts above are
  fixed; the prose is the builder's call).
- Whether `PrettyReportCallbacks`'s change needs its own dedicated unit test: it doesn't
  have one today (same as before), and the change is a timing/thread-safety deferral of
  an existing, already-indirectly-exercised call, not new business logic. Verification is
  the full EditMode suite staying green on both Unity installs, plus confirming
  `Pickle7Plus/Logs/pickle-report.txt` is freshly written after a real run there.
