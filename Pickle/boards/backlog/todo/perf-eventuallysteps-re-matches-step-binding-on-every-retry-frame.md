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

## Open Questions
