# Hooks and dependency injection

## Hook attributes

| Attribute | Scope | Tag-scoped? | Parameters |
|---|---|---|---|
| `BeforeTestRun` / `AfterTestRun` | whole test run | no (a run has no tags) | `Order` only |
| `BeforeFeature` / `AfterFeature` | one `.feature` file | yes | `Tags`/`Expression`, `Order` |
| `BeforeScenario` / `AfterScenario` | one scenario | yes | `Tags`/`Expression`, `Order` |
| `BeforeStep` / `AfterStep` | one step | yes | `Tags`/`Expression`, `Order` |

Tag scoping is either an OR-list of plain tags, or a boolean expression - mutually exclusive on
the same attribute:

```csharp
[BeforeScenario("ui", "smoke")]        // runs if the scenario carries @ui OR @smoke
[BeforeScenario(Expression = "@a and not @b")]
```

An untagged hook (no arguments at all) always runs, for every scenario/feature/step - this is
what makes tag scoping fully backward compatible with hooks written before it existed.

`Order` (default `0`) orders hooks of the same kind ascending; ties keep discovery order.

Hook methods take no parameters directly - a `[BeforeStep]`/`[AfterStep]` hook that needs to know
about the current step takes `IStepContext` via constructor injection instead (see below). A hook
method may return `void` or `IEnumerator` (pumped across frames like a step), except
`BeforeTestRun`/`AfterTestRun`, which always run bounded/synchronous since there's no live frame
pump outside a running test.

**Failure semantics:** a `Before*` hook that throws stops the rest of that kind's hooks and
re-throws immediately (so the body/scenario never runs). Every `After*` hook always runs
regardless of earlier failures; the *first* failure among them is what gets re-thrown once
they've all run. `AfterStep` always runs for the step it wraps, even if that step's own
`BeforeStep` hook failed.

## Dependency injection tiers

Three container tiers, forming a parent chain:

```
RunContainer -> FeatureContainer -> ScenarioContainer
```

- **`ScenarioContainer`** - one fresh instance per scenario, never shared across scenarios. Fully
  auto-constructing: resolving a type it doesn't already have walks that type's public
  constructors (picks the one with the most parameters), resolves each parameter recursively, and
  caches the result for the rest of the scenario. This is what lets two step classes in the same
  scenario share state just by taking the same custom type in their constructors.
- **`FeatureContainer`** - one per `.feature` file, shared by every scenario in it. Not
  auto-constructing - only what a `[BeforeFeature]` hook explicitly `Register`s is available
  here; anything else still falls through to being freshly constructed per-scenario.
- **`RunContainer`** - one per whole Test Runner invocation. Also not auto-constructing;
  populated only by `[BeforeTestRun]` hooks via `Register`.

```csharp
// Scenario-scoped: BroadCoverageArrangeSteps and BroadCoverageAssertSteps both take
// BroadCoverageContext in their constructor and get the SAME instance within one scenario.
public class BroadCoverageArrangeSteps
{
    readonly BroadCoverageContext m_Context;
    public BroadCoverageArrangeSteps(BroadCoverageContext context) => m_Context = context;
}

// Feature-scoped: cache something expensive across every scenario in one .feature file. Hook
// methods take no parameters of their own - constructor-inject the container instead, the same
// way a step class takes any other dependency.
public class SceneLoadHooks
{
    readonly FeatureContainer m_Feature;
    public SceneLoadHooks(FeatureContainer feature) => m_Feature = feature;

    [BeforeFeature("slow")]
    public void CacheSceneLoad() => m_Feature.Register(new ExpensiveSceneHandle());
}

// Run-scoped: set something up once for the whole test run - same constructor-injection shape.
public class SuiteSetup
{
    readonly RunContainer m_Run;
    public SuiteSetup(RunContainer run) => m_Run = run;

    [BeforeTestRun]
    public void StartServer() => m_Run.Register(new TestServer());
}
```

A circular constructor dependency throws rather than hanging.

## Step/scenario context

```csharp
public interface IStepContext {
    PickleStep Step { get; }
    bool? Passed { get; }
    Exception Failure { get; }
    void Attach(byte[] data, string mediaType, string name = null);
    void Attach(string filePath, string name = null);
}
public interface IScenarioContext {
    string Name { get; }
    IReadOnlyList<string> Tags { get; }
    bool? Passed { get; }
    void Attach(byte[] data, string mediaType, string name = null);
    void Attach(string filePath, string name = null);
}
```

Resolved through constructor injection exactly like any other dependency. Read them
synchronously within the hook/step itself - they're mutated in place as the scenario runs, so a
reference stashed for a later callback or Task continuation will see stale or inconsistent data.
