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

## Open Questions

- Does Unity provide a guaranteed-main-thread lifecycle hook that would be safer than relying
  on `[InitializeOnLoad]` static-constructor timing at all?
