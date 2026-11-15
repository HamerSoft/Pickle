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

**2026-11-15:** Same mechanism and status as the `PickleFeatureRun.Cache` card
(`coreclr-picklefeaturerun-cache-may-block-assembly-unload.md`): fix in progress on
branch `feat/core-clr-support`, a `#if UNITY_7000_0_OR_NEWER`-gated
`ClearPendingCleanupOnCodeReload()` method, decorated `[ClearCacheBetweenCodeLoads]`,
nulling `s_PendingCleanup`/`s_PendingOwner`. See
`docs/superpowers/plans/2026-11-15-coreclr-support.md` (Task 3).

## Open Questions
