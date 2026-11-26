---
title: Support async Task and Awaitable steps
reporter: Ruben Hamers
priority: medium
---

## Behaviour

**Checked directly against the current code:** a step or hook method can currently only return
`void` or `IEnumerator` (ADR 0004 - everything funnels through one `CoroutineRunner`). There's no
support for `async Task` steps, or for Unity 2023+'s `Awaitable` type, both of which are
increasingly how async game code gets written instead of coroutines.

Cucumber-JS supports promise-returning step definitions natively; Reqnroll supports `async Task`
steps. A project that's moved its gameplay code to `async`/`await` has to wrap every call back
into `IEnumerator` just to use it from a Pickle step.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24).

## Open Questions

- Does this need its own execution path alongside `CoroutineRunner`, or can an `async Task`/
  `Awaitable` step be adapted into the existing coroutine pump (e.g. via
  `.GetAwaiter().GetResult()`-style bridging, or yielding on the task's completion) without a
  second parallel "funnel everything through one place" mechanism that ADR 0004 was written to
  avoid needing?
- Does exception unwrapping/disposal behavior (the other half of what ADR 0004 guarantees) need
  separate verification for the `async`/`Awaitable` path, or does it fall out of the same bridge?

## Decision

Declined, 2026-11-26: not supporting `async Task`/`Awaitable` steps. A step or hook body runs on
NUnit's test thread, not Unity's main thread; an `await` in that body resumes on whatever
`SynchronizationContext` is captured, and a developer who doesn't understand that can easily end
up blocking Unity's main thread, or deadlocking, without any indication from Pickle that something
is wrong. `IEnumerator` steps don't have this hazard - they're pumped explicitly by
`CoroutineRunner` on a thread Pickle controls. Keeping everything funneled through
`CoroutineRunner` (ADR 0004) also avoids a second, harder-to-reason-about execution path. Authors
with `async`/`await` game code should wrap the call in an `IEnumerator` step.
