# Pickle Architecture (Phase 1)

Pickle is a Gherkin BDD driver for Unity's native Test Framework. Phase 1 covers EditMode and
PlayMode in the Editor only — IL2CPP/on-device builds and AI-agent-driven steps are deferred to
Phase 2.

**EditMode vs PlayMode boundary.** EditMode is for deterministic logic/unit-style scenarios (state,
calculations, rules) and runs in an Editor-only test assembly. PlayMode is for gameplay/scene/
physics/frame-timing behavior. The execution path is the same in both modes: `GherkinSuiteAttribute`
builds each scenario as a real NUnit test wrapping an `IEnumerator` method, and Unity's own test
runner pumps it (`[UnityTest]`-shaped). `CoroutineRunner` flattens nested yields and normalizes
failures but always yields back to Unity — Pickle does not install an `EditorApplication.update`
pump. A step may `yield return null` in EditMode; gameplay waits that depend on the runtime loop
belong in PlayMode.

Pickle never writes its own test runner. It parses `.feature` files into real `[Test]`/`[UnityTest]`
methods that NUnit and Unity's Test Runner discover, build, and execute exactly as if a developer
had hand-written them. Everything in this document exists to make that translation faithful.

## Pipeline at a glance

```
.feature file
     |  Gherkin.dll (vendored parser)
     v
PickleFeature / PickleScenario / PickleStep        (Parsing)
     |  ScenarioStepListBuilder (expands Scenario Outlines)
     v
PickleScenarioCase (one per runnable test)
     |  GherkinSuiteAttribute : IFixtureBuilder
     v
NUnit TestSuite / TestMethod tree                  (built at domain-reload time)
     |  NUnit / Unity Test Runner drives the test
     v
ScenarioRunner.Run(...)                             (Execution)
     |  StepRegistry.Match + ArgumentExtractor.Extract + CoroutineRunner.Invoke
     v
user step methods  <-- ScenarioContainer (per-scenario DI)
     |  IStepContext/IScenarioContext.Attach -> AttachmentStore (Logs/pickle-attachments/)
     v
PickleScenarioResult (per-step PickleStepStatus + attachments) -> ReportAccumulator   (Reporting)
     |  one Drain() at RunFinished
     +--> PrettyReportWriter            -> Logs/pickle-report.txt
     +--> HtmlReportWriter              -> Logs/pickle-report.html
     +--> CucumberMessagesReportWriter  -> Logs/pickle-report.ndjson

PickleDryRun.Run/RunAll: .feature -> ScenarioStepListBuilder -> StepRegistry.Match only (no execution)
```

## Layers

### Parsing (`Editor/Parsing`)

Pickle vendors the official Cucumber Gherkin parser (`Plugins/Gherkin.dll`) rather than
hand-rolling grammar. `GherkinDocumentLoader.Load` runs the vendored parser and maps its AST onto
Pickle's own, deliberately thin document model (`PickleDocumentModel.cs`):

- `PickleFeature` — name, tags, flattened `Background` steps, and a flat `Scenarios` list.
  `Rule:` blocks are **not** a distinct type in this model: a Rule's own Background is prepended to
  each of its scenarios' steps (after the Feature's Background), and the Rule's tags are merged
  onto each scenario, so the rest of the package never has to know Rules exist. A Rule's own
  Background steps, though flattened in this way, are still tracked
  (`PickleScenario.RuleBackgroundStepCount`) so Scenario Outline substitution can skip them,
  matching the existing Feature-level Background exclusion. A `.feature` file
  with no `Feature:` block at all (empty, whitespace-only, or comments-only - legal per the
  Gherkin spec) maps to an empty `PickleFeature` and contributes zero tests, the same as a
  `Feature:` block with zero `Scenario:`s.
- `PickleScenario` — steps, tags, and an optional `PickleExamples` (present only for a Scenario
  Outline).
- `PickleExamples` — **every** `Examples:` block of one outline, concatenated in file order (not
  just the first). `Columns` is the union of every block's headers; each row only carries its own
  block's columns, and `RowTags` carries each row's own block's tags in parallel.
- `PickleStep` — keyword, text, and an optional trailing `PickleDataTable` or doc-string. A doc
  string's media type (e.g. the `json` in ` ```json `) is preserved alongside its content; a step
  method binds either the raw `string` (content only, as before) or a `PickleDocString` (content
  + media type) as its trailing parameter.

Step patterns are compiled by `StepPatternCompiler`, which decides per-pattern whether it is a raw
regex or a Cucumber Expression (`{int}`, `{word}`, `{string}`, `{float}`, `{long}`, `{double}`,
`{byte}`, `{}` (anonymous, matches any text, resolves to `object`), literal text, compiled via
the vendored `CucumberExpressions.dll`, with Pickle supplying its own `IParameterTypeRegistry` since
the vendored library ships no default one). A pattern is treated as a raw regex if it starts with
`^` or ends with `$` (the Cucumber/Reqnroll convention), or — having no `{param}` placeholder — uses
regex-only syntax (`\d`, `.*`, `(?:...)`, etc.) that a Cucumber Expression would never contain. A raw
regex is anchored at both ends if it isn't already, so it must match a step's full text exactly like
a Cucumber Expression does.

A consumer can also register a custom named parameter type, alongside the built-ins, with its
own converter: either via a `[ParameterType(name, pattern)]` static method discovered by assembly
scanning, or via `ParameterTypes.Register<T>(name, pattern, converter)`. Both feed the same registry
inside `StepPatternCompiler`. `ArgumentExtractor` uses a registered converter for that type's capture;
for a built-in or raw-regex capture with none registered, it falls back to `ValueCoercion`, which
converts `enum`/`Nullable<T>`/`Guid` directly and otherwise falls back to `Convert.ChangeType` (see
ADR 0020). See ADR 0015, ADR 0021.

### Discovery (`Editor/Discovery`)

- **`StepAttribute`/`GivenAttribute`/`WhenAttribute`/`ThenAttribute`** mark step-definition methods.
  Pattern compilation is lazy (on first access, not in the attribute constructor), so a malformed
  pattern never throws out of `GetCustomAttributes` with no hint of which method is broken.
- **`StepRegistry`** scans assemblies/types for `StepAttribute` methods and builds `StepBinding`s
  (compiled pattern + `MethodInfo` + per-capture-group parameter type names). A method with a bad
  pattern is recorded in `InvalidDefinitions` and named in any later failure — it never aborts the
  whole scan. `Match(stepText)` throws `PickleMissingStepException` / `PickleAmbiguousStepException`
  / `PickleInvalidStepDefinitionException` as appropriate.
- **`ParameterTypeAttribute`/`ParameterTypeRegistry`/`ParameterTypes`** support custom named
  Cucumber Expression parameter types: `ParameterTypeRegistry` scans assemblies/types for
  `[ParameterType(name, pattern)]` static methods and registers each with `StepPatternCompiler`,
  recording a malformed or conflicting definition in `InvalidDefinitions` instead of aborting the
  scan; `ParameterTypes.Register<T>` is the direct-call equivalent for registration outside the scan
  model. See ADR 0015.
- **`ArgumentExtractor`** re-runs a binding's pattern against the step text, converts each capture
  to the step method's declared parameter type — via a registered custom converter when one
  applies, falling back to `ValueCoercion` (enum/`Nullable<T>`/`Guid`-aware, see ADR 0020) for
  everything else — and appends a trailing `PickleDataTable` or doc-string `string` parameter when
  the method declares one. Only `{string}` captures are unquoted (surrounding `"`/`'` stripped,
  escaped quotes unescaped) — a raw-regex or `{word}` capture keeps exactly what it matched. It
  also auto-binds a step's data table to a plain class or closed `List<T>` trailing parameter
  (reflectively, via `DataTableConverter.ToObject<T>`/`ToList<T>`) when that parameter isn't
  `PickleDataTable`, `string`, or `object` and is otherwise bindable — additive to the
  `PickleDataTable`/doc-string trailing-parameter conventions, which are checked first and
  unchanged. See ADR 0022.
- **`DataTableConverter`** provides `ToList<T>`/`ToObject<T>` extension methods on
  `PickleDataTable`, called manually from a step method's body or automatically by
  `ArgumentExtractor` (see ADR 0022). Column/key text matches a property by name —
  case/underscore/space-insensitive, or `[TableColumn]` override — and a cell reuses a registered
  custom parameter-type converter when exactly one such converter, registered from `T`'s own
  assembly, returns the property's type, else a built-in Unity-type converter with that same
  return type (ADR 0037, not assembly-scoped); otherwise `ValueCoercion` (enum/`Nullable<T>`/
  `Guid`-aware, see ADR 0020), identically to `ArgumentExtractor`. See ADR 0018.
- **`ValueCoercion`** is the shared no-custom-converter fallback used by both
  `ArgumentExtractor.Convert` and `DataTableConverter.AssignCell`: `Nullable<T>` (empty text ->
  `null`, else convert against the underlying type), `enum` (case-insensitive match, with a
  `FormatException` naming every valid value on a bad match), and `Guid` (`Guid.Parse`), falling
  back to `Convert.ChangeType` for everything else exactly as before. See ADR 0020.
- Four more built-in Cucumber Expression parameter types: `{}` (anonymous, matches any text,
  resolves to `object`), `{long}`, `{double}`, and `{byte}` — registered alongside `{int}`/
  `{float}`/`{word}`/`{string}` in `StepPatternCompiler`'s `BuiltInParameterTypeRegistry`, all
  excluded from missing-step snippet generation (`UseForSnippets: false`). See ADR 0021.
- Ten Unity value-type built-ins — `{vector2}`, `{vector3}`, `{vector2int}`, `{vector3int}`,
  `{quaternion}`, `{color}`, `{color32}`, `{rect}`, `{rectint}`, `{layermask}` — the first
  built-ins that can't convert via `Convert.ChangeType`, so `BuiltInParameterType` gained an
  optional `Converter` that `TryGetConverter` now also checks, alongside the pre-existing
  `_custom` lookup used by registered (non-built-in) types. All excluded from missing-step
  snippet generation. See ADR 0037 (see also `docs/UNITY_PARAMETER_TYPES.md`).
- **`DataTableAssert`** provides `AssertEquals`/`AssertEquals<T>` extension methods on
  `PickleDataTable` for asserting an expected table against an actual table or typed
  `IEnumerable<T>` result, throwing `PickleDataTableAssertionException` with a Cucumber-style,
  positional (not reorder-aware) row/cell diff on a mismatch. See ADR 0023.
- **`ScenarioContainer`** is a constructor-injection DI container scoped to one scenario: a fresh
  instance per scenario, so state is shared between a scenario's steps/hooks but never leaks across
  scenarios. It self-registers (`Resolve(typeof(ScenarioContainer))` returns the container itself,
  not a fresh empty one), which is what lets a step class (e.g. the built-in `Eventually`) ask for
  the container and resolve its own dependencies through it. Constructor cycles are detected and
  reported as `PickleCircularDependencyException`. It takes an optional `FeatureContainer` parent:
  `Resolve` checks that parent before constructing a type fresh, so a dependency registered into the
  feature tier is shared across the feature's scenarios while step and hook constructors look
  unchanged. Without a parent, resolution is exactly as before. See ADR 0017.
- **`FeatureContainer`** is the DI tier parallel to `ScenarioContainer`, living for one whole feature
  file (held on `PickleFeatureRun`). It never auto-constructs anything - only what a `[BeforeFeature]`
  hook explicitly `Register`s is feature-scoped. See ADR 0017.
- **`FeatureFileLocator`** finds the `.feature` files under a test assembly's `.asmdef` folder,
  stopping recursion at any nested `.asmdef`/`.asmref` boundary (so a sub-assembly's feature files
  are never built twice), and sorts results ordinally for deterministic test ordering across
  machines. It also derives `PickleTestMode` (EditMode vs PlayMode) by asking
  `UnityEditor.Compilation.CompilationPipeline` whether the assembly is Editor-only.

### Execution (`Editor/Execution`)

This is where Pickle becomes real NUnit tests.

- **`ScenarioStepListBuilder`** turns one `PickleScenario` into one or more `PickleScenarioCase`s: a
  plain scenario yields one case; a Scenario Outline yields one case per concatenated Examples row,
  substituting `<column>` placeholders into every step's text, data table cells, doc strings, and the
  outline's title. A placeholder with no matching column is left as literal text (ADR 0019).
- **`GherkinSuiteAttribute : Attribute, IFixtureBuilder`** is the single integration point with
  NUnit. Put on one empty marker class per test assembly, its `BuildFrom` fans every `.feature` file
  under that assembly's folder into a `TestSuite`, one `TestMethod` per scenario case. It builds
  these through NUnit's own `NUnitTestCaseBuilder.BuildTestMethod` — the same machinery
  `UnityTestAttribute` uses — wrapping the real, public, static
  `PickleScenarioTestMethods.RunPickleScenario(PickleFeatureRun, PickleScenarioCase) : IEnumerator`
  method. This has to be a genuine reflected method: Unity's `WorkItemFactory` decides whether to
  pump a test across frames purely by looking at the *real* return type of the backing method, never
  an attribute, so a synthetic or wrapped method would silently run as a plain `[Test]` instead of a
  frame-pumped `[UnityTest]`. A feature file that fails to parse becomes one failing placeholder test
  instead of aborting the whole suite build.
  `PickleFeatureRun` also carries its feature's tags, a lazily-built `FeatureContainer`, its real
  scenario test names, and a `ScheduledCount` - the number of those scenarios `PrettyReportCallbacks`
  counts in the tree `RunStarted` hands it (see Reporting). That tree is Unity's full, *unfiltered*
  loaded test tree, so `ScheduledCount` is only reliable for a genuinely unfiltered run; a second,
  filter-correct mechanism (below) covers `AfterFeature` under any real filter.
  `BuildScenarioContainer()` builds this feature's scenario-scoped `ScenarioContainer`, parented on its
  `FeatureContainer` and pre-registered with its `StepRegistry` and a fresh `UnityStepClock` - the one
  place both `RunPickleScenario` and the `AfterFeature` backstop below build that container from, so the
  two can't drift apart. It lazily builds
  and caches one `StepRegistry`/`HookRegistry` pair per test assembly (scanning that assembly plus
  Pickle's own, for the built-in steps), for the lifetime of the domain on Mono. Under CoreCLR, where a recompile no longer tears down the whole domain, that
  cache is cleared explicitly instead - see `ClearCacheOnCodeReload`/`[ClearCacheBetweenCodeLoads]`
  and `docs/CORECLR_SUPPORT.md` topic #1.
- **`ScenarioRunner.Run`** drives one case. When given its `PickleFeatureRun`, it also fires
  `[BeforeFeature]` before the first scheduled scenario of that feature to start and `[AfterFeature]`
  after the last to finish, so a filtered subset still gets exactly one pair. `AfterFeature` is
  guaranteed on three paths: the normal end of `Run` (the only one able to let a genuine multi-frame
  hook wait across real frames), the abandoned-scenario `Cleanup()` path, and the bounded/synchronous
  `RunPendingAfterFeatures` backstop - called both from `PrettyReportCallbacks.Callbacks.TestFinished`
  when a feature's own suite node finishes (filter-correct by construction, since Unity's
  `TestStarted`/`TestFinished` bracket exactly a suite's actually-selected children - the common trigger
  under any real filter, firing promptly rather than waiting for the whole run) and from `RunFinished`
  as the final catch-all for a feature still pending when the run ends. `RunPendingAfterFeatures`'
  per-feature routine records a report entry only when there is something genuine to say (a failure, or
  a cut-short pump), never a fake "nothing happened" entry. See ADR 0017.
  For each case it runs before-hooks, then each step in order (wrapped by a
  `[BeforeStep]`/`[AfterStep]` pass, matched via `StepRegistry.Match`, argument-bound via
  `ArgumentExtractor.Extract`, invoked and — if it returns an `IEnumerator` — driven via
  `CoroutineRunner`), then after-hooks, recording a `PickleScenarioResult`
  to `ReportAccumulator` and rethrowing the first failure (preserving its original stack trace via
  `ExceptionDispatchInfo`) so the generated NUnit test fails normally. After-hooks always run and the
  result is always recorded — on success, on a step failure, or on a before-hook failure — via a
  `try`/`finally`. If the scenario's enumerator is abandoned without being disposed (Unity does not
  dispose a timed-out test's enumerator), a static pending-cleanup slot (`s_PendingCleanup` /
  `s_PendingOwner`) ensures it is still finished off and recorded: either when the *next* scenario
  starts (can wait for frames), or — if there is no next scenario — when the Test Runner reports the
  test or the run as finished (`RunPendingCleanupFor`/`RunPendingCleanup`, called from
  `PrettyReportCallbacks`), bounded to `CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS` since neither path
  can wait for a future frame.
- **`HookRegistry`** scans for `[BeforeScenario]`/`[AfterScenario]`, `[BeforeStep]`/`[AfterStep]`, **and**
  `[BeforeFeature]`/`[AfterFeature]` methods (`void` or `IEnumerator`) and runs them against a scenario's
  container. Feature hooks are tag-scoped against the feature's own tags (`PickleFeature.Tags`), not a
  scenario's, so `[BeforeFeature("slow")]` runs when the feature file carries `@slow`. See ADR 0017.
  A hook may be scoped to one or more tags (`[BeforeScenario("ui", "smoke")]`, OR semantics); it is skipped for a
  scenario carrying none of them, matched against `PickleScenarioCase.Tags` — step hooks are scoped
  by the same scenario tags, not by anything about the individual step. Untagged hooks run for every
  scenario. Before-hooks (scenario- or step-level) stop at the first failure; after-hooks all run
  regardless, with the first failure reported. `[BeforeStep]`/`[AfterStep]` run around every step in
  `ScenarioRunner.Run`'s per-step loop: `AfterStep` always runs for the step it wraps — passed,
  failed, or skipped because its own `BeforeStep` hook failed — and a hook or step class learns the
  current step and its outcome through a constructor-injectable `IStepContext` (mutated in place by
  `ScenarioRunner`, the same way `EventuallySteps` gets `IStepClock`), never a method parameter.
  A hook's own `Order` (default `0`, every attribute) sorts same-tier hooks ascending before
  matching runs, stably — ties keep discovery order (see ADR 0024).
- **`IScenarioContext`** exposes the running scenario's `Name`/`Tags`/`Passed` the same
  constructor-injection way `IStepContext` does, mutated in place by `ScenarioRunner` as the
  scenario progresses — `Passed` is `null` until known, `true`/`false` only inside `[AfterScenario]`
  (see ADR 0025).
- **`TagExpression`**/**`PickleTagFilter`** add a small `and`/`or`/`not`/parens grammar on top of
  ADR 0014's plain OR-over-tags matching. A tag-scoped hook attribute's new `Expression` property is
  compiled once, at scan time, into `HookEntry.CompiledExpression`; `PickleTagFilter` (a
  `PICKLE_TAG_FILTER` environment variable or a settable static, CI/CLI-only) is consulted once per
  scenario in `GherkinSuiteAttribute.BuildFeatureSuite` — a non-matching scenario is never added to
  the generated fixture at all (see ADR 0026).
- **`[BeforeTestRun]`/`[AfterTestRun]`** fire once per run for each test assembly's `HookRegistry`
  that has one (deduplicated by registry identity), from `PrettyReportCallbacks.RunStarted`/
  `RunFinished` — always bounded/synchronous, since neither callback has a live coroutine pump to
  give a hook real frames. "Participating" means any assembly with a Pickle feature loaded for the
  current test mode, from the whole, unfiltered test tree test discovery already built — not only
  one whose scenarios this run's own filter actually runs (see ADR 0027's "Consequences"). They
  resolve against a new `RunContainer` DI tier, one level above `FeatureContainer` (which now
  optionally parents on it, the same fallback shape `ScenarioContainer` already uses for
  `FeatureContainer`) — a `[BeforeTestRun]` hook's own registration is visible to `[AfterTestRun]`
  and transitively to every feature/scenario (see ADR 0027).
- **`CoroutineRunner`** is the single place Pickle invokes user code and drives coroutines — used by
  `ScenarioRunner`, `HookRegistry`, and the built-in `Eventually` step alike, so failures are caught,
  unwrapped (stripping `TargetInvocationException`), and reported identically everywhere.
  `Run(inner, onFailure)` flattens **nested** `IEnumerator`s (e.g. `yield return Helper();`) onto an
  explicit stack rather than yielding them opaquely to Unity's own runner, so a failure at any nesting
  depth is caught by Pickle, not left to escape uncaught into the Test Runner. Every enumerator on the
  stack is disposed, innermost-first, when the run ends for any reason. `RunSynchronously` is a
  bounded, non-frame-waiting fallback for cleanup paths (dispose, run/test-finished callbacks) that
  cannot yield back to Unity's frame loop.
- **`BuiltInSteps/EventuallySteps`** provides `[Then(@"^eventually (.*) within (\d+) seconds?$")]`:
  looks up and retries an inner step (by text, through the same `StepRegistry` user steps use) once
  per frame until it stops throwing or a `TimeoutException` fires once `IStepClock.Now` passes the
  deadline. DI-resolution failures (circular dependency, no public constructor) and missing/ambiguous
  step lookups propagate immediately rather than being retried — they are config errors retrying can
  never fix. `UnityStepClock` backs `IStepClock` with `Time.realtimeSinceStartup` (not `Time.time`,
  which would never advance in EditMode or while `timeScale` is 0).

### Reporting (`Editor/Reporting`)

`ReportAccumulator` is a process-wide buffer `ScenarioRunner` records into as scenarios finish.
`PrettyReportCallbacks` (`[InitializeOnLoad]`) registers with Unity's `TestRunnerApi`. On `RunStarted` it
walks the test tree it is handed to compute each feature's `ScheduledCount` for that run - that tree is
actually Unity's full, *unfiltered* loaded test tree (`ICallbacks.RunStarted`'s own doc says so), so
`ScheduledCount` is correct only for a genuinely unfiltered run. On `TestFinished` it also catches a
feature whose own suite node just finished and forces its still-pending `AfterFeature`
(`ScenarioRunner.RunPendingAfterFeatures()`) - `TestStarted`/`TestFinished` fire for suite-level nodes
too, bracketing exactly a suite's actually-selected children, so this is filter-correct by construction
and is what actually fires `AfterFeature` promptly under any real filter, where `ScheduledCount` cannot.
On `RunFinished` it finishes any still-pending abandoned scenario, forces `AfterFeature` for any feature
still awaiting it (the final catch-all, for a feature still pending when the whole run ends), and drains
the accumulator through
`PrettyReportWriter` to `<project>/Logs/pickle-report.txt` — a plain-text, per-feature/scenario/step
pass-fail report alongside Unity's own editor log. See ADR 0017 and the spec's "Addendum
(post-implementation correction)" for the full story.

The same single drain also feeds `HtmlReportWriter` (`Logs/pickle-report.html`, one self-contained page
with every attachment inlined as a base64 data URI) and `CucumberMessagesReportWriter`
(`Logs/pickle-report.ndjson`, a best-effort Cucumber Messages-shaped subset, not full protocol fidelity) -
see ADR 0031. Each recorded step carries a `PickleStepStatus` (`Passed`/`Failed`/`Skipped`/`Undefined` -
steps after a failure are recorded as `Skipped`, an unbound step as `Undefined`; ADR 0028), shown by
`PrettyReportWriter` as `✔`/`✘`/`-`/`?`. `IStepContext.Attach`/`IScenarioContext.Attach` write bytes or a
file straight to disk through `AttachmentStore` (`Logs/pickle-attachments/<feature - scenario>/`) and
record a `PickleAttachment` on the step's or scenario's result (ADR 0029).

### Tooling (`Editor/Tooling`)

`GherkinSuiteScaffolder` adds a `Tools/HamerSoft/Pickle/Add Gherkin Suite Marker` menu item: select a test
assembly's folder, and it writes the one concrete `[GherkinSuite]` marker class that assembly needs,
deriving its namespace by walking up to the nearest `.asmdef` and converting that assembly's name
(falling back to the folder name when no `.asmdef` is found).

`DryRunMenu` adds `Tools/HamerSoft/Pickle/Dry Run`, which calls `PickleDryRun.RunAll()` (also the
parameterless `-executeMethod` entry point for CI): it parses every feature file of every assembly carrying a
`[GherkinSuite]` marker and matches each step against the step registry without running any scenario or hook,
reporting undefined/ambiguous steps and parse failures (ADR 0030).

`AgentDocsScaffolder` adds `Tools/HamerSoft/Pickle/Scaffold Agent Docs`, which calls `Scaffold()` (also the
parameterless `-executeMethod` entry point for CLI/CI use): it writes a vendor-neutral `AGENTS.md` section and
the `.claude/skills/pickle-bdd/` Claude Code skill into the consumer project, throwing if an existing
`AGENTS.md`'s Pickle-managed block is ambiguous rather than letting a CLI/CI run report success while leaving
it untouched (ADR 0038, ADR 0039).

`FeatureFileBrowserWindow` (`Editor/Tooling/FeatureBrowser`) adds `Tools/HamerSoft/Pickle/Feature File Browser`:
an `EditorWindow` that lists every `.feature` file in the project (`FeatureFileDiscovery`) in a folder tree
(`FeatureFileTree`), rebuilt live when `FeatureFileChangeWatcher` observes an import of a changed/added/removed
`.feature` file. Selecting a file parses it once (`FeatureParseCache`) and previews it with Gherkin keyword
highlighting (`GherkinLineRenderer`); Edit opens it in the configured code editor, falling back to the OS
default app when the editor declines a `.feature` extension it doesn't recognize, Show in Explorer reveals it
on disk, and an optional Neovim button (shown only when `NvimSupport.IsAvailable`) launches it in a
platform-appropriate terminal. A tag filter field writes straight through to `PickleTagFilter.Expression` (the
same filter `PICKLE_TAG_FILTER` sets for CI) after validating it via `TagExpression.Parse`, persists the raw
text via `EditorUserSettings` across Editor sessions, and — through `FeatureExclusionChecker`/
`ScenarioFilterAnnotator` — dims excluded files in the tree and excluded scenario lines in the preview; the
filter itself only takes effect for an actual test run the next time the Test Runner rebuilds its test list.

## Key design decisions

The full decision records - context, alternatives considered, and consequences - live in
[`docs/adr/`](adr/README.md) (ADRs 0001-0008 cover the ones below). This section stays as a
quick-reference summary.

- **Real NUnit objects, not a custom runner.** Pickle's generated tests are indistinguishable from
  hand-written ones to NUnit, Unity's Test Runner, CI result parsers, and the Test Runner window —
  because they *are* `TestMethod`/`TestSuite` instances built by NUnit's own builder, wrapping a real
  reflected method.
- **Coroutines are the only multi-frame mechanism**, and they all funnel through one place
  (`CoroutineRunner`) so exception handling, unwrapping, and disposal are identical whether the
  `IEnumerator` came from a step, a hook, or the built-in retry step, and whether it's nested one or
  several levels deep.
- **Scenario-scoped DI, not global state.** A fresh `ScenarioContainer` per scenario means step
  classes can share state via constructor injection within a scenario without any risk of leaking
  into the next one — important since Unity reuses the same AppDomain across scenarios in a run.
- **A flat document model.** `Rule:` blocks and multiple `Examples:` blocks are normalized away
  during parsing (not threaded through the rest of the pipeline as special cases), so execution,
  outline expansion, and reporting only ever deal with "a scenario has some steps and maybe one
  examples table."
- **Editor-only exclusion is enforced by `.asmdef`, not convention.** Pickle's own `Editor.asmdef`
  and the generated `Tests.PlayMode.asmdef` both carry `"defineConstraints": ["UNITY_INCLUDE_TESTS"]`
  plus `"autoReferenced": false`, so test-only assemblies (which reference
  `UnityEditor.TestRunner`/`UnityEngine.TestRunner` and NUnit) are never pulled into a player build —
  Unity's special-cased `Editor` folder convention alone does not cover the PlayMode test assembly,
  which legitimately needs to run in-Editor but must still never ship.
- **One failing placeholder test beats one crashed suite.** A feature file that fails to parse is
  isolated to its own failing test rather than throwing out of `IFixtureBuilder.BuildFrom`, which
  would otherwise take down every other feature file in the assembly. A Scenario Outline placeholder
  with no matching Examples column no longer produces a placeholder test: it is left as literal text
  (ADR 0019), so the outline builds normally and fails at invocation time as an ordinary
  undefined-step failure if nothing binds to the literal text.

## Known, accepted limitations (Phase 1)

These were raised and explicitly accepted during the final branch review (see
`docs/superpowers/plans/2026-11-06-pickle-phase1-deterministic-driver.md`); they are not blockers,
just scoped-out for now:

- Step/hook discovery (`PickleFeatureRun.StepAssembliesFor`) only scans a test assembly's own
  `.asmdef` plus Pickle's built-in assembly — not every assembly `CompilationPipeline` reports as a
  test assembly. A step class split into a separate shared assembly outside the marker's own is not
  found. A narrower, documented widening (scan the marker assembly's own `.asmdef` references) exists
  as a future option if this bites.
- IL2CPP and on-device (non-Editor) test execution, and AI-agent-driven step implementations, are
  Phase 2 — intentionally out of scope here.
