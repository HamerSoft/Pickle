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

## Open Questions
