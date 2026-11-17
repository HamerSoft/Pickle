# 0004. Funnel all multi-frame execution through one coroutine runner

**Status:** Accepted
**Date:** 2026-11-05

## Context

Steps, hooks, and the built-in `Eventually` retry step can all return `IEnumerator` to run
across multiple frames, like a `[UnityTest]`. Each of these call sites could invoke and drive
coroutines independently, or share one mechanism.

## Decision

Every multi-frame invocation funnels through one place, `CoroutineRunner`
(`Editor/Execution/CoroutineRunner.cs`), used identically by `ScenarioRunner`, `HookRegistry`,
and `EventuallySteps`. Its `Run(inner, onFailure)` flattens **nested** `IEnumerator`s (e.g.
`yield return Helper();`) onto an explicit stack rather than yielding them opaquely to Unity's
own runner, catches and unwraps failures (stripping `TargetInvocationException`) identically
regardless of nesting depth or call site, and disposes every enumerator on the stack,
innermost-first, when the run ends for any reason.

## Consequences

- Exception handling, unwrapping, and disposal behave identically whether the `IEnumerator`
  came from a step, a hook, or the retry step, and regardless of nesting depth - one bug fix
  here fixes it everywhere.
- A failure at any nesting depth is caught by Pickle itself, never left to escape uncaught into
  the Test Runner.
- `RunSynchronously` exists as a bounded, non-frame-waiting fallback specifically for cleanup
  paths (dispose, run/test-finished callbacks) that cannot wait for a future frame - a
  deliberate, narrow exception to "always drive coroutines across real frames," not a general
  shortcut.

## References

- `docs/ARCHITECTURE.md` - "Coroutines are the only multi-frame mechanism."
- `Editor/Execution/CoroutineRunner.cs`.
