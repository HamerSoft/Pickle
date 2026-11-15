---
title: 'CoreCLR: PrettyReportCallbacks static ctor may run off main thread'
reporter: Ruben Hamers
priority: medium
---

## Behaviour

Tracked in `docs/CORECLR_SUPPORT.md`, topic #2. `PrettyReportCallbacks`
(`Editor/Reporting/PrettyReportCallbacks.cs:14`) is `[InitializeOnLoad]`, and its static
constructor calls `ScriptableObject.CreateInstance<TestRunnerApi>()` - a main-thread-only
Unity API. Unity's CoreCLR guide states static constructor timing changes from "first
JITted" to "first used," and warns explicitly about static constructors that used to run on
the main thread now running on background threads instead. If this one fires off-thread
under CoreCLR, the `CreateInstance` call would likely throw.

## Progress

**2026-11-15:** Tested empirically against a real CoreCLR editor (Unity `7000.0.0a12`,
project `~/Projects/Unity/Pickle7Plus`): the static constructor did *not* crash there -
a clean 166/166 EditMode run produced zero exceptions. That's not a guarantee for future
stable releases, and the guide's own risk is real, so applying the defensive fix anyway.
**Fixed** in commit `64a612e` on branch `feat/core-clr-support`: deferred the
`CreateInstance<TestRunnerApi>()` + `RegisterCallbacks` call out of the static constructor
into a method scheduled via `EditorApplication.delayCall`, answering the open question
below directly. Universal fix, no `#if` needed - harmless on Mono too. Verified: full
EditMode suite green on both installs, and `Logs/pickle-report.txt` confirmed freshly
written after a real run on both, proving the deferred registration still fires in time
for `RunFinished`. See `docs/superpowers/plans/2026-11-15-coreclr-support.md` (Task 4).

## Open Questions

- ~~Does Unity provide a guaranteed-main-thread lifecycle hook that would be safer than relying on `[InitializeOnLoad]` static-constructor timing at all?~~ Yes - `EditorApplication.delayCall`, used in the fix above.
