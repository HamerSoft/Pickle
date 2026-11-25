---
title: Group 4 - hook system (gap analysis)
date: 2026-11-24
reporter: Ruben Hamers
status: design
---

# Group 4 - hook system

## Intent and why

Four `group-4-hook-system` board cards, all found during the Cucumber/Reqnroll gap analysis
(2026-11-24), bundled into one plan/PR at the reporter's request, the same way group-2 was:

- `add-beforetestrun-and-aftertestrun-hooks`
- `add-hook-ordering-control`
- `expose-scenario-context-to-hooks`
- `support-tag-expressions-for-hooks-and-filters`

All four touch `HookRegistry` (`Editor/Execution/HookRegistry.cs`) and build directly on the
tag-scoped/step-level/feature-scoped hook precedent already shipped in ADRs 0014/0016/0017. A
fifth, new backlog card - `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` -
was created while scoping the tag-expression card below, and is **not** implemented here (see
Non-goals).

Each card's own "Open Questions" left a product decision unresolved. Those were settled directly
with the reporter rather than guessed:

- Tag expressions are needed for **both** hook scoping and scenario filtering (not hooks alone).
- Filtering is **CI/CLI-only** for now - no Feature File Browser or Test Runner UI integration.
  That UI work is deliberately split into its own card (see Non-goals), created immediately per
  the reporter's explicit request, rather than folded in here.

## Goals

- **Run-wide hooks.** `[BeforeTestRun]`/`[AfterTestRun]` - a new hook tier above feature hooks,
  firing once per run for each test assembly's `HookRegistry` that has one (not once per feature
  file, and not once per scenario), triggered from `PrettyReportCallbacks.RunStarted`/
  `RunFinished`.
- **A first-class run-scoped DI tier.** A new `RunContainer`, parallel to `FeatureContainer`
  (ADR 0017), so state a `[BeforeTestRun]` hook registers is visible to every feature's and
  scenario's own container via the existing parent-fallback chain - directly answering that
  card's own open question ("does Pickle's hook/DI model need a first-class run-scoped tier") in
  the affirmative, rather than leaving it to `[SetUpFixture]`.
- **Hook ordering.** An `Order` property (default `0`, ascending, stable within equal values) on
  every hook attribute - the six existing ones plus the two new run-level ones - applied
  independently within each already-separate per-tier list (`_beforeHooks`, `_afterSteps`, ...),
  after tag/expression matching has already selected which hooks apply to this invocation.
- **Scenario context.** A new `IScenarioContext` (`Name`, `Tags`, `Passed`), resolvable the same
  constructor-injection way `IStepContext` already is (ADR 0016), registered into the scenario's
  `ScenarioContainer` before `[BeforeScenario]` hooks run and mutated in place as the scenario
  progresses.
- **Tag expressions.** A small boolean grammar (`and`/`or`/`not`/parens over `@tag` literals,
  matching Cucumber's own tag-expression spec) used by **two** independent consumers:
  - Hooks: every tag-scoped hook attribute (`[BeforeScenario]`/`[AfterScenario]`/`[BeforeStep]`/
    `[AfterStep]`/`[BeforeFeature]`/`[AfterFeature]`) gains an `Expression` property, alongside
    the existing `params string[] tags` OR-shortcut (unchanged, so no existing hook breaks).
  - Filtering: a new static `PickleTagFilter`, read from a `PICKLE_TAG_FILTER` environment
    variable (or set programmatically), consulted once per scenario at suite-build time in
    `GherkinSuiteAttribute.BuildFeatureSuite` - a non-matching scenario is never added to the
    generated fixture at all.

## Non-goals

- **Editor UI for the tag filter.** Tracked as its own new card,
  `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` (`group-4-hook-system`,
  `relates-to` the tag-expression card), created by this plan rather than scope-crept into it -
  the reporter's explicit instruction. `PickleTagFilter`'s public shape (a settable static
  property) is deliberately simple enough for that future card to read/write without needing to
  change anything built here.
- **`Eventually`'s inner-step retries getting `[BeforeStep]`/`[AfterStep]` or ordering.** Already
  out of scope per ADR 0016; untouched here.
- **Cross-run state.** `RunContainer` lives for exactly one Test Runner invocation (reset at
  `RunStarted`), never across two separate runs in the same Editor session - mirroring
  `FeatureContainer`'s own one-feature-file lifetime, one tier up.
- **Aborting the whole Unity test run on a `[BeforeTestRun]` failure.** Not possible from
  `ICallbacks.RunStarted` (Unity has already committed to what it's running by the time it's
  called) and not attempted - see Decisions for how the failure is still made visible.
- **Translating `TagExpression` into NUnit's own `--testFilter`/category-filter syntax.**
  Considered and rejected when choosing the filtering approach (see Approaches) - hooks need
  their own evaluator regardless, so reusing NUnit's filter engine for the other half wouldn't
  reduce the amount of code written, only add a translation step with its own risk.

## Approaches considered

1. **Tag-expression filtering: own grammar + CI env var (chosen) vs. translate into NUnit's
   filter syntax vs. own grammar + Feature File Browser UI now.** Own grammar, CI/env-var-only -
   the reporter's explicit choice (see Intent). Translating into NUnit's syntax doesn't save the
   hook-side parser (still needed, since hook tag-scoping has nothing to do with NUnit's test
   filter) and adds an unverified-surface-area risk (whether the Editor UI and CLI `-testFilter`
   honor the same filter-string subset is undocumented). Building the Editor UI now was the other
   live option; deferred to its own card per the reporter.
2. **Run-level DI: a new `RunContainer` tier (chosen) vs. no new tier, `[BeforeTestRun]`/
   `[AfterTestRun]` resolve against a plain, throwaway `ScenarioContainer` with no upward
   visibility.** The card's own open question explicitly raises "a first-class run-scoped tier...
   to fit naturally alongside the existing step/scenario/feature tiers" - chosen, both because
   it's what was asked and because the motivating case ("one-time setup shared across the whole
   suite," e.g. a server or browser started once) needs feature/scenario code to actually *see*
   what a `[BeforeTestRun]` hook registered, which a throwaway, unreachable container can't give.
   The smaller alternative is noted here, not built: it would still satisfy
   `add-beforetestrun-and-aftertestrun-hooks` literally (hooks run once, state persists between
   `[BeforeTestRun]` and `[AfterTestRun]` on the one container instance kept alive for both calls)
   but not the "shared across the whole suite" framing in the card's own Behaviour section.
3. **`[BeforeTestRun]`/`[AfterTestRun]` reuse `HookEntry`/`RunAndRethrow`/`RunHooks` (chosen) vs.
   a dedicated, simpler mechanism with no tag matching at all.** Reused, with `Tags` always empty
   (so `Matches` is unconditionally true) - the same "grow one more hook pair, same machinery"
   pattern ADR 0016/0017 already established for step- and feature-level hooks, at the cost of a
   `Tags`/`Expression` field that is always meaningless for this one tier (acceptable; a run has
   no tags to scope against, and a dedicated structure would duplicate `RunAndRethrow`/`RunHooks`
   for one caller's worth of savings).
4. **Hook ordering: an `Order` property on each attribute (chosen) vs. a separate
   `[HookOrder(n)]` attribute layered on top of the existing ones.** A property on the existing
   attributes - one less attribute type to learn, and `Order` is read at the same
   `GetCustomAttribute<T>()` call site already reading `Tags`/`Expression`, instead of a second
   reflection lookup per hook method.
5. **Scenario context: a new `IScenarioContext` (chosen) vs. reusing `FeatureContainer`'s
   container for it, vs. widening `IStepContext` itself.** A new, separate interface - mirroring
   exactly how the card's own open questions frame the choice, and because `IStepContext` is
   documented (ADR 0016) as scoped to "the currently running step," semantically distinct from
   "the scenario as a whole." Not folded into `FeatureContainer`-style registration, since
   `IScenarioContext` must be *mutated in place* by `ScenarioRunner` every step (matching
   `IStepContext`'s own established pattern) rather than registered once and left alone.

## Decisions

### Hook ordering (`Editor/Execution/HookRegistry.cs`)

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeScenarioAttribute : Attribute
{
    public IReadOnlyList<string> Tags { get; }
    public string Expression { get; set; }
    public int Order { get; set; } // default 0
    public BeforeScenarioAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
}
```

(Same two new properties added to `AfterScenarioAttribute`, `BeforeStepAttribute`,
`AfterStepAttribute`, `BeforeFeatureAttribute`, `AfterFeatureAttribute`, and the two new
`BeforeTestRunAttribute`/`AfterTestRunAttribute` below - `Order` on all eight, `Expression` on the
six tag-scoped ones only.)

- `HookEntry` grows an `Order` field (`int`, default `0`) and an `Expression` field (`string`,
  nullable), alongside the existing `Tags`.
- `RunHooks` sorts its snapshot (`hooks.ToArray()`) with `.OrderBy(e => e.Order)` **before**
  filtering by `Matches` - `OrderBy` is a stable sort in .NET, so hooks with equal `Order`
  (including the existing, unchanged default of every hook today) keep today's discovery order.
  Ordering happens once per tier's own list (`_beforeHooks`, `_afterSteps`, ...), never across
  tiers - directly answering the card's own open question: ordering is per-hook-type, with no
  interaction with the tag/feature/step tiers beyond being computed independently inside each.
- `ScanMethod` logs `Debug.LogError` and **skips registering** a method whose attribute has both
  a non-empty `Tags` list and a non-null `Expression` - mirroring ADR 0015's "a malformed/
  conflicting definition is recorded, not thrown" precedent exactly (a `throw` inside the
  attribute's own constructor, reached via `GetCustomAttribute<T>()` during assembly scanning,
  would risk aborting the whole scan for one bad hook - the same blast-radius reasoning ADR 0015
  already rejected once).

### Tag expressions (`Editor/Execution/TagExpression.cs`, new; `PickleTagFilter.cs`, new)

```csharp
public class PickleTagExpressionException : Exception { ... }

internal static class TagExpression
{
    /// Parses once; `and` < `or` in precedence is backwards from most languages' habits but
    /// matches Cucumber's own tag-expression grammar exactly - `or` binds looser than `and`,
    /// `not` binds tightest, parens override. Keywords are matched case-insensitively (the
    /// Cucumber spec's own choice); tag operands stay case-sensitive, unchanged from ADR 0014.
    public static Func<IReadOnlyList<string>, bool> Parse(string expression);
}

public static class PickleTagFilter
{
    // Lazily defaults from the PICKLE_TAG_FILTER environment variable on first read if never set
    // explicitly; null/empty means "no filter, everything matches" - the existing behavior.
    public static string Expression { get; set; }
    internal static bool Matches(IReadOnlyList<string> tags);
}
```

- A small recursive-descent parser (`or`-expr -> `and`-expr (`or` `and`-expr)*, `and`-expr ->
  `not`-expr (`and` `not`-expr)*, `not`-expr -> `not`? primary, primary -> `(` or-expr `)` |
  tag-literal), compiled once into a `Func<IReadOnlyList<string>, bool>` closure rather than kept
  as an inspectable tree - nothing here ever needs to walk the tree again after parsing.
  Malformed input (unbalanced parens, a dangling operator, an empty expression) throws
  `PickleTagExpressionException` naming the expression and the position, the same
  "`FormatException`/named exception on bad input" precedent `ValueCoercion` and `Guid.Parse`
  already follow for a different kind of malformed string.
- Tag literals accept a leading `@` or not (stripped via the existing
  `ScenarioStepListBuilder.StripTagPrefix`), matching every other tag entry point in the codebase.
- **Hooks:** `HookEntry` stays a `readonly struct` - nothing mutates it after it's added to a
  list. Its tag-expression predicate is therefore compiled **eagerly**, when the hook is scanned
  (`ScanMethod`, and the manual `AddBeforeScenario`-style overloads), into a new
  `Func<IReadOnlyList<string>, bool> CompiledExpression` field set once at `HookEntry`
  construction - not parsed lazily on first match, and never reparsed. `Matches` checks
  `CompiledExpression` first when non-null; otherwise falls back to the existing OR-over-`Tags`
  check, byte-for-byte unchanged. An untagged, expression-less hook still always runs, exactly as
  today. A malformed `Expression` (`TagExpression.Parse` throwing `PickleTagExpressionException`
  during the scan) is logged via `Debug.LogError` and the hook is skipped entirely - the same
  "recorded, not thrown, one bad definition can't abort the whole scan" handling as the
  `Tags`+`Expression`-both-set case below, and visible the moment the assembly is scanned rather
  than the first time some scenario happens to try to match it.
- **Filtering:** `GherkinSuiteAttribute.BuildFeatureSuite`'s scenario loop gains one guard:
  ```csharp
  foreach (var scenarioCase in cases)
  {
      if (!PickleTagFilter.Matches(scenarioCase.Tags))
          continue; // never built into a test, never added to run.ScenarioTestNames or the suite
      ...
  }
  ```
  A filtered-out scenario is invisible, the same way Cucumber's own `--tags` CLI flag makes a
  non-matching scenario simply not collected - not `[Ignore]`d, not shown greyed-out (that's
  exactly the UI work the new, separate card covers). A feature where every scenario is filtered
  out produces an empty suite with no tests; `[BeforeFeature]`/`[AfterFeature]` correctly never
  fire for it, since nothing in `run.ScenarioTestNames` ever gets populated for that feature.
- `PickleTagFilter.Expression`'s env-var default is read lazily, once, the first time `Matches`
  (or the property getter) is consulted - consistent with every other lazy, per-session static
  cache in this codebase (`HookRegistry`'s own assembly cache, `PickleFeatureRun.Cache`). Setting
  it explicitly (the future Editor-UI card's path) simply overwrites that cached value; nothing
  here resets it on a code reload, since the CI use case this ships for never recompiles mid-run.

### Scenario context (`Editor/Execution/ScenarioRunner.cs`)

```csharp
public interface IScenarioContext
{
    string Name { get; }
    IReadOnlyList<string> Tags { get; }
    /// null until the scenario's outcome is known - true inside a passing [AfterScenario], false
    /// inside a failing one, and still null inside every [BeforeScenario] hook.
    bool? Passed { get; }
}
```

- `PickleScenarioContext` (private, mirroring `PickleStepContext`): `Name`/`Tags` set once at
  construction from `scenarioCase.TestName`/`scenarioCase.Tags`; `Passed` set by
  `ScenarioRunner.Run` immediately before each `hooks.RunAfterScenario(...)` call (including the
  abandoned-scenario `Cleanup()` path, where it is set `false`), from the same `failure` variable
  the rest of `Run` already tracks - no new failure-tracking logic, just one more place that reads
  the existing one.
- Registered into the scenario's `ScenarioContainer` at the exact same point `IStepContext` already
  is (`container.Register<IScenarioContext>(scenarioContext);`, right alongside the existing
  `container.Register<IStepContext>(stepContext);` call) - before `[BeforeFeature]` even runs, so
  it is resolvable from any hook tier for this scenario, matching `IStepContext`'s own documented
  availability window.
- Same read-safety caveat as `IStepContext` (ADR 0016): safe to read synchronously or from within
  the hook/step's own pumped `IEnumerator`, not from a stashed reference read later. Documented on
  the interface itself, not only here, matching precedent.
- `RunAfterFeatureAndRecord` (`ScenarioRunner`'s forced-`AfterFeature` backstop) already manually
  registers `IStepContext` into the container it builds, since `PickleFeatureRun.BuildScenarioContainer`
  can't register it itself. It must do the same for `IScenarioContext` - a placeholder
  `PickleScenarioContext` with `Name = "[AfterFeature, forced]"` (matching the synthetic
  `ScenarioTestName` this path already records), `Tags = feature.FeatureTags`, `Passed = null`
  (there is no one scenario this backstop is "for"). Without this, a mixed-scope `[AfterFeature]`
  hook class that injects `IScenarioContext` would resolve fine on the normal in-`Run()` path but
  throw on the backstop path - and ADR 0017 already calls the backstop path "the common case under
  any filter," which the tag-expression filtering added by this same design makes more common
  still, not less.

### Run-wide hooks and `RunContainer` (`HookRegistry.cs`, `Editor/Discovery/RunContainer.cs` new,
`FeatureContainer.cs`, `ScenarioRunner.cs`, `PrettyReportCallbacks.cs`)

```csharp
[AttributeUsage(AttributeTargets.Method)]
public class BeforeTestRunAttribute : Attribute { public int Order { get; set; } }
[AttributeUsage(AttributeTargets.Method)]
public class AfterTestRunAttribute : Attribute { public int Order { get; set; } }
```

```csharp
// Editor/Discovery/RunContainer.cs - same shape as FeatureContainer, one tier up.
public class RunContainer
{
    public void Register<T>(T instance);
    internal bool TryResolve(Type type, out object instance);
}
```

- `FeatureContainer` gains an optional `RunContainer parent` constructor parameter; its
  `TryResolve` falls back to `parent?.TryResolve(type, out instance) ?? false` when nothing is
  registered locally - the exact fallback shape `ScenarioContainer.Resolve` already uses for its
  own `FeatureContainer` parent (ADR 0017), one tier further up.
- `HookRegistry` grows `_beforeTestRun`/`_afterTestRun` lists (`HookEntry`, `Tags` always empty)
  and `RunBeforeTestRun(ScenarioContainer container, List<HookFailure> failures)`/
  `RunAfterTestRun(...)`, built on the existing `RunHooks` - no new matching logic (point 3 in
  Approaches).
- A new small static holder on `ScenarioRunner` (alongside its existing `_pendingCleanup`/
  `PendingAfterFeature` run-lifetime statics): one `RunContainer` and one `ScenarioContainer`
  (the latter pre-registered with the former, the same self-registration style
  `ScenarioContainer`'s own constructor already uses for its `FeatureContainer` parent), both built
  fresh and kept alive for the whole run - so a `[BeforeTestRun]` hook's own
  `container.Register<T>(...)` call is visible to `[AfterTestRun]` even with nothing put into
  `RunContainer` at all, and visible to every feature's `FeatureContainer` (and transitively every
  scenario) when it *is* registered there instead. The pair lives as `internal static` properties
  on `ScenarioRunner` (e.g. `CurrentRunContainer`), lazily created on first access - so a direct
  `ScenarioRunner.Run` caller bypassing the Test Runner entirely (`ScenarioRunnerTests`, the same
  fallback ADR 0017 already documents for `ScheduledCount`) still gets a working instance, just
  without a real run boundary - and explicitly reset to a fresh pair at the start of
  `RunBeforeTestRun()`, so a genuine Test Runner invocation always starts with exactly one clean
  `RunContainer`. `PickleFeatureRun.FeatureContainer`'s existing
  `_featureContainer ??= new FeatureContainer();` becomes
  `_featureContainer ??= new FeatureContainer(ScenarioRunner.CurrentRunContainer);` - the one line
  that actually threads the two tiers together; nothing else about `PickleFeatureRun` changes.
- `ScenarioRunner.RunBeforeTestRun()`/`RunAfterTestRun()` (new public static methods, mirroring
  the existing `RunPendingCleanup`/`RunPendingAfterFeatures` shape): walk
  `PickleFeatureRun.FeatureSuitesByFullName.Values.Select(r => r.Hooks).Distinct()` - every
  `HookRegistry` already built for a feature discovered in *this* run (test discovery runs before
  `RunStarted`, so every Pickle feature's registry already exists by then) - and run each unique
  registry's `[BeforeTestRun]`/`[AfterTestRun]` hooks exactly once against the one shared
  `ScenarioContainer` above. Deduplicated by registry identity, since several features in the same
  test assembly share one cached `HookRegistry` (`PickleFeatureRun.For`) and must not run that
  assembly's `[BeforeTestRun]` hooks once per feature. **This means "once per run" is really "once
  per run, per participating test assembly's `HookRegistry`"**: a run touching two separate Pickle
  test assemblies (e.g. a project with Pickle features in both an EditMode and a PlayMode test
  assembly) fires each assembly's own `[BeforeTestRun]`/`[AfterTestRun]` once each, not a single
  global firing shared across both. Cucumber/Reqnroll have no equivalent case to compare against
  (each scans exactly one glue/binding classpath per run); this is a direct, intentional
  consequence of Pickle's existing per-assembly `HookRegistry` cache (ADR-adjacent, predating this
  design), not a new limitation invented here.
- Called from `PrettyReportCallbacks.Callbacks.RunStarted` (after `ComputeScheduledFeatureCounts`)
  and `RunFinished` (before `ScenarioRunner.RunPendingCleanup()`, so an abandoned scenario's own
  `[AfterScenario]`/`[AfterFeature]` still run before the whole-run `[AfterTestRun]` does - the
  same "innermost finishes first" ordering the existing tiers already have relative to each
  other). Both callback methods are synchronous (`void`, not an `IEnumerator`) with no live
  coroutine pump available, unlike every other hook tier's normal path - so a `[BeforeTestRun]`/
  `[AfterTestRun]` hook that returns `IEnumerator` is **always** run bounded/synchronous via
  `CoroutineRunner.RunSynchronously` (the same `RunBounded` helper `ScenarioRunner` already uses
  for the abandoned-scenario and forced-`AfterFeature` backstops), never given real frames. This
  is a genuine, permanent limitation of this tier (not a backstop for a filtered/edge case the way
  it is for `AfterFeature`) and must be documented as such on the attributes themselves.
- A `[BeforeTestRun]`/`[AfterTestRun]` failure cannot be attributed to any one NUnit test (there is
  no scenario running yet, or ever again, when these fire). Mirroring
  `RunAfterFeatureAndRecord`'s own precedent for exactly this "hook failure with nothing to fail"
  situation: logged loudly via `Debug.LogError`/`Debug.LogException`, and recorded as a synthetic
  `PickleScenarioResult` (`ScenarioTestName = "[BeforeTestRun]"`/`"[AfterTestRun]"`) so it still
  shows up in `pickle-report.txt` - never silently swallowed, never able to fail or abort the
  Unity run itself (not possible from `ICallbacks.RunStarted`/`RunFinished` - see Non-goals).
- `RunStarted`/`RunFinished` fire for **every** Unity test run, including ones with no Pickle
  feature at all. `ScenarioRunner.RunBeforeTestRun()`/`RunAfterTestRun()` are no-ops (nothing
  logged, nothing recorded) whenever `FeatureSuitesByFullName` holds no registry with any
  `[BeforeTestRun]`/`[AfterTestRun]` hook - cheap and silent for a plain-NUnit test run, matching
  how every other Pickle callback hook already behaves when there's nothing Pickle-specific to do.

## What's left to the builder

- Exact wording of `PickleTagExpressionException`'s message beyond naming the expression and
  position (fixed above only in shape, not final text).
- Whether one combined ADR covers all four cards, or one per sub-feature (run-wide hooks +
  `RunContainer`; ordering; scenario context; tag expressions) - the plan should follow the
  one-ADR-per-feature granularity ADRs 0014-0019 already established, same call group-2's design
  doc made for its own four sub-features.
- The new `expose-tag-expressions-in-the-feature-file-browser-test-runner-ui` card's exact body
  wording (already drafted when it was created during this scoping conversation - board
  housekeeping, not implementation).
- Precise placement of the `PickleTagFilter`-consulting guard relative to `UniqueName`/
  `usedTestNames` bookkeeping in `BuildFeatureSuite` - the sketch above shows the right loop and
  the right outcome (filtered scenarios never reach any of that bookkeeping), not a line-for-line
  diff.
