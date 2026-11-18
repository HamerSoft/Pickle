---
title: BeforeStep/AfterStep hooks
date: 2026-11-17
reporter: Ruben Hamers
status: design
---

# BeforeStep/AfterStep hooks

## Intent and why

From `Pickle/boards/backlog/in-progress/add-before-step-and-after-step-hooks.md`: `HookRegistry`
(`Editor/Execution/HookRegistry.cs`) only knows `[BeforeScenario]`/`[AfterScenario]`. `ScenarioRunner.Run`
(`Editor/Execution/ScenarioRunner.cs`) runs those once each, before and after the whole per-step loop -
nothing runs around an *individual* step. A team debugging an intermittent UI scenario wants to
screenshot or log timing after every step to narrow down where things go wrong; today that means
duplicating logging code into every step method, since nothing generic wraps each step.

## Goals

- `[BeforeStep]`/`[AfterStep]` hook methods, discovered by the same assembly-scanning
  `HookRegistry` already does for scenario hooks, run around every step in a scenario.
- `AfterStep` always runs for the step it wraps, whether that step passed, failed, or never ran because
  its own `BeforeStep` hook failed - this is the hook pair's main value (seeing exactly the step that
  failed), not an edge case to special-case away.
- A hook method takes **no parameters** (matching every existing Pickle hook) and learns what step it's
  wrapping, and - for `AfterStep` - whether it passed and why it failed, through a new
  `ScenarioContainer`-resolvable `IStepContext`, the same constructor-injection mechanism `Eventually`
  already uses for `IStepClock`. Not NUnit's `TestContext`: that API is read-mostly (nothing in this
  codebase ever writes to it - the one existing use, `ScenarioRunner.CurrentTestFullName()`, only reads
  `Test.FullName`) and is scoped at the whole-test (= whole-scenario) level, not per-step.
- Tag-scoped the same OR-over-a-tag-list way `[BeforeScenario]`/`[AfterScenario]` already are (ADR 0014),
  scoped to the running scenario's tags - no separate per-step targeting mechanism.
- A failing `BeforeStep` hook behaves like the step itself failing: the step's own action never runs,
  the failure is recorded against that step, and the scenario stops there (after `AfterStep` still runs
  for it, per the Goal above).
- A failing `AfterStep` hook stops the scenario there too, even when the step it just ran after passed -
  consistent with every other failure already stopping a scenario; an `AfterStep` hook is not a
  side-channel that's incapable of influencing the result.

## Non-goals

- No step-text-based targeting (e.g. "only around a step matching this pattern") - scenario-tag scoping,
  matching the existing precedent, is the only targeting mechanism.
- No change to `BeforeScenario`/`AfterScenario`'s own behavior or signatures.
- No new reporting format - step-hook failures are recorded into the existing `PickleStepResult`/report
  pipeline the same way scenario-hook failures already are, with their own prefix.
- No interaction with the built-in `Eventually` step (`EventuallySteps.Eventually`,
  `Editor/Execution/BuiltInSteps/EventuallySteps.cs`). `Eventually` matches, resolves, invokes, and
  pumps its *inner* step entirely by itself inside its own retry loop - it never goes through
  `ScenarioRunner.Run`'s per-step loop at all. `BeforeStep`/`AfterStep` therefore fire once, around the
  outer `"eventually X within N seconds"` step, never once per retry of `X` underneath, and
  `IStepContext.Step` stays set to that outer step's text for the whole retry window. `Eventually` is a
  polling primitive for eventual-consistency waits, not an ordinary step; firing a hook on every retry
  attempt (potentially many per second) doesn't match what a "log/screenshot after this step" hook is
  for, and wiring `Eventually` into the step-hook machinery per attempt would be a separate, larger
  piece of scope - a future card's problem if it turns out to matter in practice.

## Approaches considered

1. **A separate `StepHookRegistry` alongside `HookRegistry`.** Rejected - `HookRegistry.ScanMethod`
   already visits every method once per assembly scan; checking two more attribute types on that same
   visit is a trivial addition, and `BeforeStep`/`AfterStep` share essentially all of `HookRegistry`'s
   existing matching/tag-normalization logic (`Matches`, `NormalizeTags`) and its `CoroutineRunner`-pumped
   execution shape. A second registry would duplicate all of that for no benefit, and `PickleFeatureRun`
   would need a second cache slot for it.
2. **Extend `HookRegistry` itself with `_beforeSteps`/`_afterSteps` lists (the same private `HookEntry`
   struct already used for scenario hooks) and two more `RunBeforeStep`/`RunAfterStep` method pairs,
   mirroring `RunBeforeScenario`/`RunAfterScenario`'s existing public/internal overload shape** - chosen.
   Zero new registry/cache tier; `PickleFeatureRun.For` keeps scanning exactly the assemblies it already
   does, into the one `HookRegistry` it already caches.
3. **Pass the step's info as explicit hook-method parameters** (e.g. `AfterStep(PickleStep step, bool
   passed, Exception failure)`) instead of an injectable context. Rejected - every other Pickle hook is
   parameterless; this would be the only hook type with a parameter list to get right once and live with
   forever, where a resolvable `IStepContext` reuses a mechanism (`ScenarioContainer.Register`/`Resolve`)
   that already exists and needs no new API on `ScenarioContainer` itself.

## Decisions

### `IStepContext`, mutated in place by `ScenarioRunner`

```csharp
public interface IStepContext
{
    PickleStep Step { get; }
    bool? Passed { get; }
    Exception Failure { get; }
}
```

A `private sealed class PickleStepContext : IStepContext` (settable properties, internal to
`ScenarioRunner.cs`) is constructed once per scenario and registered into the `ScenarioContainer` via
the existing `container.Register<IStepContext>(stepContext)` - no change needed to `ScenarioContainer`
itself, which already supports seeding an instance for a type and returning the same cached instance to
every later `Resolve` call for that type (confirmed: `ScenarioContainer.Resolve` caches per type in
`_instances`, exactly the "shared between steps within the scenario" behavior this needs). `ScenarioRunner`
updates the *same* instance's properties before/after each step - `Step` set (and `Passed`/`Failure`
reset to `null`) at the top of each iteration, `Passed`/`Failure` set once that step's outcome is known -
so any hook or step class holding an injected `IStepContext` reference always sees the current step's
state at the moment it runs, without `ScenarioContainer` needing to re-resolve anything.

**This guarantee holds only for a synchronous read, or a read from within the hook/step's own
pumped `IEnumerator` execution** - the only two ways Pickle ever drives a hook or step body. If a
consumer instead stashes the injected `IStepContext` reference and reads it later from something
outside that pump chain (an event handler, `EditorApplication.delayCall`, a `Task` continuation), the
read happens whenever that callback actually fires - by which point `ScenarioRunner` may already have
mutated the same instance for a later step, with no way for the reader to tell. `IStepContext`'s XML
doc must say this explicitly: read it synchronously or from the hook/step's own coroutine, never store
it for a deferred read.

### `HookRegistry` grows two more hook pairs

`BeforeStepAttribute`/`AfterStepAttribute` (same file, same shape as `BeforeScenarioAttribute`/
`AfterScenarioAttribute`: `public BeforeStepAttribute(params string[] tags) => Tags =
HookRegistry.NormalizeTags(tags);`). `HookRegistry` gains `_beforeSteps`/`_afterSteps`
(`List<HookEntry>`, the existing private struct, reused as-is), `AddBeforeStep`/`AddAfterStep` (mirroring
`AddBeforeScenario`/`AddAfterScenario`, for tests that register without the attribute), and
`RunBeforeStep`/`RunAfterStep` with the exact same public (optional `scenarioTags`, no `failures` list,
for simple callers/tests) and internal (`scenarioTags` required, `List<HookFailure> failures`, for
`ScenarioRunner`) overload pairs `RunBeforeScenario`/`RunAfterScenario` already have.
`ScanMethod` gains two more `GetCustomAttribute<T>(inherit: false)` checks on the same method it already
visits for the scenario-hook attributes - one assembly scan still discovers every hook type.
`BeforeStep` hooks stop at the first failure (`stopAtFirstFailure: true`, matching `BeforeScenario`);
`AfterStep` hooks all run regardless (`stopAtFirstFailure: false`, matching `AfterScenario`) - both reuse
`RunAndRethrow`/`RunHooks` exactly as they stand today, with the step-hook lists passed in instead of the
scenario-hook ones.

### `ScenarioRunner.Run`'s per-step loop, restructured once, not patched at every exit point

Today's loop has two places a step's outcome can turn into a failure and `break` immediately: the
catch block around match/extract/resolve/invoke (`ScenarioRunner.cs:199-206`, which already covers a
missing/ambiguous step, a DI-resolution failure, and a synchronously-thrown step method together) and
the post-pump failure check (`ScenarioRunner.cs:222-227`). Since `AfterStep` must run after *either*
outcome - and after a `BeforeStep` failure, soon to be a third source - duplicating "run `AfterStep`
hooks, then break" at each site would be real duplication. Instead,
restructure the loop body into one straight-line sequence per iteration, so `AfterStep` has exactly one
call site:

1. Reset `stepContext` for this step (`Step = step`, `Passed = null`, `Failure = null`).
2. Run `BeforeStep` hooks. If any fails: record it (new prefix, below) as this step's failure, set
   `stepContext.Passed = false` / `Failure = <hook's exception>`, and **skip step 3** (the step's own
   action never runs) - but still fall through to step 4.
3. *(Only if `BeforeStep` didn't fail)* match, extract arguments, resolve the instance, invoke, and pump
   the step exactly as today; on any failure, record it and set `stepContext.Passed = false` / `Failure`
   the same way; on success, set `stepContext.Passed = true` and record the passing result.
4. Run `AfterStep` hooks, unconditionally. Record any failure the same way `AfterScenario` failures are
   recorded today (`if (failure == null) failure = afterStepHookFailure;` - first failure wins, an
   `AfterStep` failure on an otherwise-passing step still becomes *the* failure).
5. If `failure != null` at this point (from `BeforeStep`, the step itself, or `AfterStep`), `break` out of
   the loop - the scenario stops, exactly as it does today on a step failure, just now with one more
   source of "failure" to check.

**Report entries must still show the step's own text** - that is the whole point of the Goals section's
"seeing exactly the step that failed." A `BeforeStep` failure therefore gets recorded keyed by `step.Text`
itself (not a separate hook-only line with no step text at all, the way `BEFORE_HOOK_PREFIX +
f.HookName` works for scenario hooks, which have no single step to point at): `new
PickleStepResult(step.Text, false, $"[BeforeStep] {f.HookName}: {f.Exception.Message}")`. An `AfterStep`
failure is different - the step itself already got its own pass/fail entry from step 3 (or, if
`BeforeStep` already failed, from the entry above), so `AfterStep`'s failure is a *second*, separate
entry, naming both the hook and the step it ran after:
`new PickleStepResult($"[AfterStep] {f.HookName} (after: {step.Text})", false, f.Exception.Message)`.

The abandoned-scenario cleanup path (`Cleanup()`, the pending-cleanup machinery) is untouched - it only
ever runs the scenario's *after-scenario* hooks when a scenario is abandoned mid-flight; it has no notion
of "mid-step" to begin with (the enumerator is simply disposed wherever it happened to be suspended), so
`AfterStep` for whatever step was in flight when a scenario is abandoned is not run - the abandoned-step
report entry (`ABANDONED_STEP_TEXT`) already covers that case without a step-level hook needing to fire.

## What's left to the builder

- Exact `IStepContext`/`PickleStepContext` file placement - `ScenarioRunner.cs` (co-located with its
  sole owner/mutator, matching how `HookFailure` lives in `HookRegistry.cs`) is the natural fit, but a
  separate small file is equally defensible.
- Exact wording of the `[BeforeStep]`/`[AfterStep]` XML doc comments.
- Whether a dedicated ADR is warranted (a new public attribute pair plus a new public `IStepContext`
  interface) - past comparable changes (ADR 0010, ADR 0014, ADR 0015) suggest yes.
