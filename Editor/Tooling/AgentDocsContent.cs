using System.Collections.Generic;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// The actual markdown content <see cref="AgentDocsScaffolder"/> writes into a consumer
    /// project: a tool-neutral <c>AGENTS.md</c> section, plus a Claude Code skill with the same
    /// content and Claude-specific triggers/progressive disclosure.
    /// </summary>
    public static class AgentDocsContent
    {
        public const string AgentsSectionBody =
@"## Pickle: Gherkin BDD tests for this Unity project

This project uses [Pickle](https://github.com/HamerSoft/Pickle), a Gherkin BDD driver for
Unity's native Test Framework. A `.feature` file's scenarios become real NUnit `[Test]`/
`[UnityTest]` objects, discovered and run by Unity's own Test Runner - no custom runner, no
separate results format. Works on both Mono and CoreCLR.

### Writing a scenario

1. Write a `.feature` file under a test assembly's folder, e.g.
   `Tests/PlayMode/Features/GoldPickup.feature`:

   ```gherkin
   Feature: Picking up gold

     Scenario: Walking into a coin adds it to the wallet
       Given the wallet is empty
       When the player walks into a coin
       Then the wallet contains 1 gold
   ```

2. Write step definitions anywhere in that same assembly, using `[Given]`/`[When]`/`[Then]`:

   ```csharp
   public class GoldSteps
   {
       [Given(""the wallet is empty"")]
       public void GivenTheWalletIsEmpty() { /* ... */ }

       [Then(""the wallet contains {int} gold"")]
       public void ThenTheWalletContainsGold(int amount) { /* ... */ }
   }
   ```

   A step method can also return `IEnumerator` to pump across multiple frames, exactly like
   `[UnityTest]`.

3. A step pattern is either a **Cucumber Expression** or a **raw regex**, decided automatically:
   a pattern containing a `{...}` placeholder (e.g. `{int}`) is always a Cucumber Expression,
   even if it also starts with `^` or ends with `$` as literal text. Otherwise, a pattern
   starting with `^`/ending with `$`, or containing regex-only syntax (`\d`, `.*`, `(?:...)`,
   etc.), is a raw regex; anything else - including plain literal text with no placeholders at
   all - is a Cucumber Expression.

4. Add exactly one `[GherkinSuite]`-marked class to the test assembly so Pickle fans its
   `.feature` files out into tests - select the assembly's folder in the Project window and run
   **Tools -> HamerSoft -> Pickle -> Add Gherkin Suite Marker** to generate it.

### Hooks and dependency injection

Eight hook attributes run code around a scenario, step, feature, or whole test run:
`BeforeTestRun`/`AfterTestRun`, `BeforeFeature`/`AfterFeature`, `BeforeScenario`/`AfterScenario`,
`BeforeStep`/`AfterStep`. All but the test-run pair can be scoped to tags, either as an OR-list
(`[BeforeScenario(""ui"", ""smoke"")]`) or a boolean `Expression` (`and`/`or`/`not`/parens), and
ordered with `Order` (ascending, ties keep discovery order).

Step classes receive dependencies through constructor injection from a fresh, scenario-scoped DI
container - two step classes in the same scenario that both take the same custom type in their
constructor get the same instance. A hook class that constructor-injects a `FeatureContainer`/
`RunContainer` can `Register` an instance into it to share that instance across every scenario in
a feature, or every scenario in the whole run, respectively.

### Checking everything resolves, without running it

**Tools -> HamerSoft -> Pickle -> Dry Run** (or `PickleDryRun.RunAll()` from a CI script) checks
that every step in every `.feature` file resolves to a step definition, without running any
scenario - useful to catch a typo'd step or a forgotten step definition in seconds.

### Built-in parameter types

Beyond the standard Cucumber Expression types (`{int}`, `{float}`, `{word}`, `{string}`,
`{long}`, `{double}`, `{byte}`, and the untyped `{}`), Pickle ships ten built-in Unity
value-type parameters (`{vector3}`, `{color}`, `{quaternion}`, etc.) usable in any step pattern
with no setup. See `docs/UNITY_PARAMETER_TYPES.md` in the Pickle package for the full reference,
including literal syntax and examples for each one.
";

        public static readonly IReadOnlyDictionary<string, string> SkillFiles = new Dictionary<string, string>
        {
            ["SKILL.md"] =
@"---
name: pickle-bdd
description: Use when writing or running Gherkin BDD tests for this Unity project with Pickle - creating or editing a .feature file, adding a Given/When/Then step definition, wiring up a Pickle hook (BeforeScenario/AfterScenario/BeforeStep/AfterStep/BeforeFeature/AfterFeature/BeforeTestRun/AfterTestRun), or when asked to ""write a .feature file"", ""add a Pickle step definition"", ""add a Pickle hook"", or ""add a Gherkin test in Unity"".
---

# Pickle BDD

Pickle turns a `.feature` file's scenarios into real NUnit `[Test]`/`[UnityTest]` objects, run by
Unity's own Test Runner. See this project's root `AGENTS.md` for the Pickle section's tool-neutral
basics (writing a scenario, step patterns, hooks/DI, the dry-run check, built-in parameter types)
- this skill adds agent-specific guidance on top of that.

## Quick start

1. Write the `.feature` file next to the test assembly it belongs to.
2. Write step definitions with `[Given]`/`[When]`/`[Then]`, preferring a Cucumber Expression
   (`{int}`, `{word}`, ...) over a raw regex unless the pattern genuinely needs regex syntax.
3. Make sure the test assembly has one `[GherkinSuite]`-marked class (**Tools -> HamerSoft ->
   Pickle -> Add Gherkin Suite Marker** generates it if missing).
4. Before claiming a scenario works, run **Tools -> HamerSoft -> Pickle -> Dry Run**
   (`PickleDryRun.RunAll()`) first - it catches an unbound step or typo'd pattern in seconds,
   without running anything. Then run the actual scenario through the Test Runner / `unity test`.

## Worked examples

`Tests/PlayMode/EndToEnd/SampleSteps/` in the Pickle package has a complete, broad-coverage
feature exercising hooks, cross-class dependency injection, data tables, and doc strings
together - read `BroadCoverageHooks.cs`, `BroadCoverageContext.cs`, `BroadCoverageArrangeSteps.cs`,
and `BroadCoverageAssertSteps.cs` for real, working patterns to copy rather than inventing your
own hook/DI structure from scratch.

## Going deeper

- `references/step-definitions.md` - Cucumber Expression vs. raw regex rules, custom parameter
  types, data table conversion, doc-string media types.
- `references/hooks-and-dependency-injection.md` - all eight hook attributes, tag scoping,
  ordering, failure semantics, and the three DI container tiers.
- `references/parameter-types.md` - the full built-in parameter type table (Cucumber built-ins
  plus Pickle's ten Unity value types).
",

            ["references/step-definitions.md"] =
@"# Step definitions

## Cucumber Expressions vs. raw regex

A `[Given]`/`[When]`/`[Then]` pattern is classified automatically:

1. If it contains a real Cucumber Expression placeholder (`{name}`, not an escaped `\{`), it is
   **always** a Cucumber Expression - even if it also starts with `^` or ends with `$` as literal
   text.
2. Otherwise, if it starts with `^` or ends with `$` (the Cucumber/Reqnroll raw-regex convention),
   it's a **raw regex**.
3. Otherwise, if it contains regex-only syntax (`\d \D \w \W \s \S`, wildcards `.* .+ .?`, or
   `(?...)` group constructs), it's a **raw regex**.
4. Otherwise - including plain literal text with no placeholders at all - it's a **Cucumber
   Expression**.

A raw regex is auto-anchored (`^...$`) if it isn't already, so it always matches the whole step
text, the same way a Cucumber Expression does.

`[Given]`/`[When]`/`[Then]` all allow multiple attributes on one method, so a single step method
can have several pattern aliases.

## Custom parameter types

Register a custom Cucumber Expression parameter type one of two ways:

- **Attribute**, discovered by the same assembly scan that finds step methods - a static method,
  exactly one `string` parameter, non-`void` return:

  ```csharp
  [ParameterType(""swatch"", @""red|green|blue"")]
  public static Color ParseSwatch(string raw) => raw == ""red"" ? Color.red : Color.green;
  ```

- **Direct call**, e.g. from `[InitializeOnLoadMethod]` (must run before the first scenario,
  since patterns compile lazily on first read):

  ```csharp
  ParameterTypes.Register<Color>(""swatch"", @""red|green|blue"", raw => ParseSwatch(raw));
  ```

  (Pick a name that isn't already a built-in - see `references/parameter-types.md`'s Reserved
  names section. Pickle already ships `{color}` for hex colors; `swatch` here is just an example
  of registering your own distinct parameter type.)

Registering a built-in name (any of the ones in `references/parameter-types.md`) throws/logs a
conflict; re-registering the exact same `(name, pattern, converter)` is an idempotent no-op. A
custom type is excluded from Pickle's missing-step snippet generator, and only one pattern is
supported per custom type name.

## Data tables and doc strings

A step's data table can be converted manually:

```csharp
public List<T> ToList<T>(this PickleDataTable table) where T : new();   // header row + N rows
public T ToObject<T>(this PickleDataTable table) where T : new();       // two-column key/value table
```

Column/key-to-property matching is case/underscore/space-insensitive, or pin it explicitly with
`[TableColumn(""name"")]` on the property. Per-cell conversion reuses any custom `[ParameterType]`/
`ParameterTypes.Register<T>` converter in scope before falling back to `Convert.ChangeType`.

Or skip the manual call entirely - a step method can declare a typed trailing parameter instead
of `PickleDataTable`, and it's bound automatically:

```csharp
[Given(""the quest log contains:"")]
public void GivenTheQuestLogContains(List<InventoryItem> items) { ... }   // auto List<T> binding

[Given(""the settings are:"")]
public void GivenTheSettingsAre(QuestSettings settings) { ... }           // auto plain-class binding
```

A closed `List<T>` always auto-binds; a plain class or struct auto-binds if it's non-abstract with
a usable parameterless constructor or at least one settable public property. A bare primitive or
enum isn't eligible either way, automatic or manual: `ToObject<T>`/`ToList<T>` match table
keys/headers to *properties* on `T`, and a primitive or enum has no properties - there's nothing
for Pickle to bind onto it.

A doc string binds to a plain `string` trailing parameter by default. Declare a `PickleDocString`
instead to also get its media type (the `json` in a fenced doc string opened with ```json):

```csharp
[Given(""the payload is:"")]
public void GivenThePayloadIs(PickleDocString doc) { /* doc.Content, doc.MediaType */ }
```
",

            ["references/hooks-and-dependency-injection.md"] =
@"# Hooks and dependency injection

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
[BeforeScenario(""ui"", ""smoke"")]        // runs if the scenario carries @ui OR @smoke
[BeforeScenario(Expression = ""@a and not @b"")]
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

    [BeforeFeature(""slow"")]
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
",

            ["references/parameter-types.md"] =
@"# Built-in parameter types

## Cucumber built-ins

| Placeholder | .NET type | Notes |
|---|---|---|
| `{int}` | `int` | |
| `{long}` | `long` | |
| `{float}` | `double` | |
| `{double}` | `double` | same regex as `{float}`, kept distinct for naming clarity |
| `{byte}` | `byte` | |
| `{word}` | `string` | one word, no whitespace |
| `{string}` | `string` | quoted |
| `{}` | `object` | anonymous - untyped capture, zero conversion |

## Unity value-type built-ins

| Placeholder | .NET type | Literal syntax | Example |
|---|---|---|---|
| `{vector2}` | `Vector2` | `(x, y)` | `(1, 2)` |
| `{vector3}` | `Vector3` | `(x, y, z)` | `(1, 2, 3)` |
| `{vector2int}` | `Vector2Int` | `(x, y)`, whole numbers | `(1, 2)` |
| `{vector3int}` | `Vector3Int` | `(x, y, z)`, whole numbers | `(1, 2, 3)` |
| `{quaternion}` | `Quaternion` | `(x, y, z)` Euler degrees | `(0, 90, 0)` -> `Quaternion.Euler(0,90,0)` |
| `{color}` | `Color` | `#RRGGBB` or `#RRGGBBAA` | `#FF0000` |
| `{color32}` | `Color32` | same hex syntax as `{color}` | `#00FF00` |
| `{rect}` | `Rect` | `(x, y, width, height)` | `(0, 0, 100, 50)` |
| `{rectint}` | `RectInt` | same shape, whole numbers | `(0, 0, 100, 50)` |
| `{layermask}` | `LayerMask` | quoted, comma-separated layer names | `""Player, Enemy""` (OR of bits) |

Example: `Given the player moves to {vector3}` matches `Given the player moves to (1, 2, 3)`.

See `docs/UNITY_PARAMETER_TYPES.md` in the Pickle package for the full reference.

## Reserved names

All of the above names are reserved exactly like a built-in keyword - a project's own
`[ParameterType(""color"", ...)]` or `ParameterTypes.Register<T>(""vector3"", ...)` must pick a
different name (e.g. `{swatch}`); built-ins can never be overridden.
",
        };
    }
}
