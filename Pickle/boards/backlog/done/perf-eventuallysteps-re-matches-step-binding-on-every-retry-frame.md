---
title: 'Perf: EventuallySteps re-matches step binding on every retry frame'
reporter: Ruben Hamers
priority: low
---

## Behaviour

From the /code-review pass. `EventuallySteps.Eventually`'s retry loop
(`Editor/Execution/BuiltInSteps/EventuallySteps.cs:43`) re-runs `StepRegistry.Match` and
`ArgumentExtractor.Extract` on every frame-driven retry iteration, even though the inner
step's text never changes between retries. An `eventually X within 30 seconds` step retries
roughly once per editor frame, so it repeats the full step-binding regex scan and argument
conversion up to ~1800 times instead of once before the loop. Not a correctness bug - just
avoidable repeated work that compounds across a suite with several such steps.

## Details

Mechanical fix, no design choices to make: `_registry.Match(innerStepText)`,
`ArgumentExtractor.Extract(binding, ...)`, and the step instance's `_container.Resolve(...)`
all depend only on `innerStepText`, which is fixed for the lifetime of one `Eventually(...)`
call - none of the three needs to happen more than once, even though the loop retries many
times. Hoisted all three above the `while (true)` loop; only the per-attempt invocation
(`CoroutineRunner.Invoke`/pumping the coroutine) stays inside it. The existing
"propagate immediately on a missing/ambiguous step or DI failure" behavior is unchanged -
those exceptions now throw before the loop even starts, which is the same observable timing
as before (they already always threw on the first iteration).

Verified with a new regression test (`Eventually_MatchesTheInnerStepBindingOnlyOnce_AcrossMultipleRetries`)
using a counting `StepRegistry` subclass (`Match` made `virtual` to support this): asserts
`Match` is called exactly once across a run that retries 3 times. `StepRegistry.Match` ->
made virtual to make this instrumentable.

Verified: EditMode suite 165/166 - the one failure (`FeatureFileLocatorTests`) is the
same pre-existing, unrelated issue noted on the two previous cards, untouched here.

## Open Questions

None.
