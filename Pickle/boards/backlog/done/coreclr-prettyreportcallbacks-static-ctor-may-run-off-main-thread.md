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
a clean EditMode run produced zero exceptions. That's not a guarantee for future stable
releases, and the guide's own risk is real, so applying the defensive fix anyway. **Fixed**
in commit `64a612e` on branch `feat/core-clr-support`, **revised after the final-branch
review** flagged that the first version's `EditorApplication.delayCall +=` was itself a
non-atomic static-field mutation (not actually safe in the exact scenario it targeted) and
was never checked against Play Mode's own reloads: replaced with `[InitializeOnLoadMethod]`,
which Unity invokes directly on the main thread once per domain load (including Play Mode),
with no static-constructor timing involved at all and no deferred-callback race.
`[InitializeOnLoad]` was removed from the class - no longer needed. Verified: full EditMode
*and* PlayMode suites green on both installs (EditMode 166/166 on `2022.3.16f1`, 168/168 on
`7000.0.0a12`; PlayMode 6/6 and 4/4), and `Logs/pickle-report.txt` confirmed freshly written
after a real EditMode run on both. See `docs/superpowers/plans/2026-11-15-coreclr-support.md`
(Task 4).

## Open Questions

- ~~Does Unity provide a guaranteed-main-thread lifecycle hook that would be safer than relying on `[InitializeOnLoad]` static-constructor timing at all?~~ Yes - `[InitializeOnLoadMethod]`, used in the fix above (an earlier revision used `EditorApplication.delayCall`, which review found had its own, narrower race).
