---
title: 'CoreCLR: ScenarioRunner pending-cleanup statics across mid-run recompile'
reporter: Ruben Hamers
priority: low
---

## Behaviour

Tracked in `docs/CORECLR_SUPPORT.md`, topic #3. `ScenarioRunner.s_PendingCleanup`/
`s_PendingOwner` (`Editor/Execution/ScenarioRunner.cs:48-52`) are normally cleared
synchronously within one scenario run. A recompile happening mid-scenario (editing code
while a test runs) could leave a stale closure sitting in a static field, capturing types
from an assembly that's since changed, with nothing to reset it automatically under
CoreCLR's no-domain-reload model. Narrower edge case than the other two CoreCLR cards -
lower severity.

## Progress

**2026-11-15:** **Fixed** in commit `d5858d2` on branch `feat/core-clr-support`, same
mechanism as the `PickleFeatureRun.Cache` card: a `#if UNITY_7000_0_OR_NEWER`-gated
`ClearPendingCleanupOnCodeReload()` method, decorated `[ClearCacheBetweenCodeLoads]`,
nulling `_pendingCleanup`/`_pendingOwner`. `ScenarioRunner` also had to become
`static partial class` (same `UAC0031` requirement found while fixing the cache card).
Verified against both Unity installs: 2022.3.16f1 (18/18, unaffected) and
`7000.0.0a12` (19/19, including the new regression test). See
`docs/superpowers/plans/2026-11-15-coreclr-support.md` (Task 3).

## Open Questions
