# Pickle — Phase 1 Design: Deterministic Gherkin Driver for Unity

Date: 2026-11-05
Status: proposed, awaiting approval

## Intent and why

Pickle is a Unity package (`com.hamersoft.pickle`) that lets gameplay,
integration, and system behavior be specified as Gherkin `.feature` files
and executed as real tests inside Unity's own Test Framework (NUnit-based
Test Runner). It must run under both of Unity's managed-runtime scripting
backends — Mono and the newer CoreCLR backend — without relying on
anything either one can't do.

Two audiences write these specs: QA, and (later, in Phase 2) AI agents
that both author scenarios and execute some steps live. This document
covers only the deterministic foundation — parsing, step discovery, test
generation, state handling, reporting — that both audiences will sit on
top of. The agent-execution layer is an explicit follow-on (Phase 2),
designed once this foundation exists, because it reuses this phase's
step registry rather than inventing a parallel mechanism.

## Goals

- `.feature` files, written in plain Gherkin, become real, individually
  discoverable and runnable tests in Unity's Test Runner — one test per
  Scenario, one per Examples row for Scenario Outlines.
- Step definitions are a global, reusable vocabulary (Cucumber/SpecFlow
  style) — any `[Given]`/`[When]`/`[Then]` method anywhere in a test
  assembly can be matched by any `.feature` file's step text. No
  per-feature one-off step classes.
- Steps can wait across multiple frames (animations, physics, UI
  transitions) using plain coroutines — no new async dependency.
- State flows naturally between the steps of one scenario, without
  leaking into any other scenario.
- Works identically on Mono and CoreCLR in the Editor (EditMode and
  PlayMode) today, and is not designed in a way that forecloses an
  IL2CPP / on-device test-player milestone later.
- Uses the official Cucumber Gherkin parser (vendored into the package)
  rather than a hand-rolled one.

## Non-goals (this document)

- Agent-executed steps, agent-authored spec tooling, any live-LLM
  integration. That's Phase 2, built on top of this phase's step
  registry.
- IL2CPP / on-device test builds. Explicitly a later milestone; this
  design just avoids choices that would make that migration harder
  (e.g. runtime code generation, which IL2CPP can't do).
- Rich reporting (living documentation, HTML). Phase 1 ships a plain,
  Cucumber-"pretty"-style text report written to a file as a CI
  artifact; anything beyond that is future work.

## Anti-goals

- Silent resolution of ambiguous step matches. If a step's text matches
  more than one registered binding, that must be a loud failure naming
  every conflicting binding — never a silent pick.
- State leaking between scenarios. Isolation between scenarios is
  non-negotiable; only state *within* one scenario's own steps is shared.
- A parallel, bespoke Gherkin grammar. If the official parser's AST
  covers something, Pickle consumes that AST — it doesn't reinvent
  parsing for tags, Examples tables, data tables, or doc strings.

## Constraints

- Unity minimum version per `package.json`: 2021.3.
- Existing package dependencies already declared: `com.unity.nuget.newtonsoft-json`
  and `com.unity.nuget.mono-cecil`. This design is written to make use of
  them rather than add redundant ones — Newtonsoft for any structured
  data Pickle needs to serialize (e.g. a future build-time step
  manifest), Mono.Cecil as the natural tool for *static* assembly
  inspection if/when step discovery needs to happen without loading and
  executing an assembly (relevant to the later IL2CPP milestone, not
  Phase 1).
- No UniTask, no `async Task` step signatures. Step methods return
  either `void` or `IEnumerator`.
- No C# 9+-only constructs like `record` types — they need a
  `LangVersion`/`csc.rsp` bump that isn't on by default and is an easy
  thing to get out of sync between Mono and CoreCLR. Small data-holder
  types use plain `readonly struct`s instead.
- `.feature` files must live inside a test assembly's folder tree (under
  `Tests/EditMode/...` or `Tests/PlayMode/...`), never inside a runtime/
  shipping assembly's folder tree.

## Architecture overview

### Package layout (relevant pieces)

```
com.hamersoft.pickle/
  Editor/                          # existing asmdef, step-building machinery lives here
    Parsing/                       # vendored official Gherkin parser + thin wrappers
    Discovery/                     # step-registry + feature-file discovery
    Runtime support for NUnit test building (IFixtureBuilder/ITestBuilder)
    Reporting/                     # pretty-text reporter
  Plugins/                         # vendored Gherkin parser DLL (from NuGet)
  Tests/
    Editor/                        # EditMode .feature files + EditMode step defs (exists)
    PlayMode/                      # PlayMode .feature files + PlayMode step defs (to add)
```

### Feature file discovery and mode selection

Pickle locates `.feature` files via `AssetDatabase.FindAssets` (Editor
only, for Phase 1) restricted to each test assembly's folder tree. Which
Unity test mode a given `.feature` file runs under is **derived, not
declared**: Pickle asks `CompilationPipeline.GetAssemblies()` which
assembly owns that folder, and whether that assembly's platform
restriction is Editor-only (→ EditMode) or not (→ PlayMode). No
`@editmode`/`@playmode` tag exists — the file's location already answers
the question, and a tag that could disagree with the location would just
be a new way to get this wrong.

### Parsing

The official Cucumber Gherkin C# parser is vendored as a compiled DLL
(pulled from NuGet, shipped as a binary inside `Plugins/`, so consuming
the package needs no NuGet tooling). Pickle calls it to produce a
standard Gherkin AST (Feature → Scenario/Scenario Outline → Steps,
Background, Tags, Examples tables, data tables, doc strings) and builds
its own thin model on top where convenient.

### Step definition discovery

Any public instance method, in any class, tagged with `[Given]`,
`[When]`, or `[Then]` (string pattern — see "left to the builder" for
regex-vs-expression-syntax) is a step binding. Discovery is a reflection
scan over the relevant test assembly/assemblies; nothing is matched by
class name or file name.

```csharp
readonly struct StepBinding
{
    public readonly Regex Pattern;
    public readonly MethodInfo Method;
    public readonly Type DeclaringType;

    public StepBinding(Regex pattern, MethodInfo method, Type declaringType)
    {
        Pattern = pattern;
        Method = method;
        DeclaringType = declaringType;
    }
}

class StepRegistry
{
    readonly List<StepBinding> _bindings = new();

    public void ScanAssembly(Assembly asm)
    {
        foreach (var type in asm.GetTypes())
            foreach (var method in type.GetMethods())
                foreach (var attr in method.GetCustomAttributes<StepAttribute>())
                    _bindings.Add(new StepBinding(attr.CompiledPattern, method, type));
    }

    public StepBinding Match(string stepText)
    {
        var matches = _bindings.Where(b => b.Pattern.IsMatch(stepText)).ToList();

        if (matches.Count == 0)
            throw new PickleMissingStepException(stepText);

        if (matches.Count > 1)
            throw new PickleAmbiguousStepException(stepText, matches);

        return matches[0];
    }
}
```

An ambiguous match is a thrown exception naming every conflicting
binding (declaring type + method) — it fails the scenario loudly rather
than guessing.

Default scan scope is every assembly Unity's own `CompilationPipeline`
reports as a Test Assembly (the same boundary that already governs
where `.feature` files are allowed to live) — not "every loaded
assembly." The registry is built lazily on first use and cached for the
lifetime of the domain (Unity already tears down and rebuilds static
state on every recompile/domain reload, so that's the natural cache
invalidation point; no extra invalidation logic needed). The optional
asmdef-scoped restriction mentioned below is a further narrowing on top
of this default, for if two unrelated modules' steps ever collide.

### Turning scenarios into NUnit tests (no codegen to disk)

Rather than generating a `.feature.cs` file per feature (SpecFlow's
classic approach), Pickle builds NUnit tests dynamically at test-
discovery time, using NUnit's fixture-builder extensibility. Nothing is
ever written to disk; a change to a `.feature` file is picked up the
next time the Test Runner refreshes, with no separate compile/codegen
step.

NUnit's `IFixtureBuilder` only fires on an attribute it finds, via
reflection, on a type that already exists in the compiled assembly — it
cannot discover anything by scanning the filesystem on its own. So a
feature file can't become a fixture purely by existing; *something* in
the assembly has to carry the attribute that triggers discovery.

The fix is **one trigger class per test assembly, not one per feature
file**: each test assembly (`Tests/EditMode`, `Tests/PlayMode`) gets a
single, Pickle-provided marker class — authored once when the assembly
is set up, never touched again — and that one attribute's `BuildFrom`
fans out into as many `TestSuite`s as there are `.feature` files
reachable from that assembly's folder. `IFixtureBuilder.BuildFrom` is
free to return any number of suites regardless of what triggered it, so
this is a legitimate use of the extensibility point, not a workaround.
QA only ever touches `.feature` files after that one-time setup — no
per-feature stub class, ever.

```csharp
// One of these per test assembly. Written once, not per feature.
[GherkinSuite]
public class PickleEntryPoint { }

public class GherkinSuiteAttribute : Attribute, IFixtureBuilder
{
    public IEnumerable<TestSuite> BuildFrom(ITypeInfo typeInfo)
    {
        var assembly = typeInfo.Assembly;
        var featureFiles = FeatureFileDiscovery.FindAll(assembly); // AssetDatabase scan, scoped to this assembly's folder tree

        foreach (var featurePath in featureFiles)
        {
            var document = GherkinDocument.Parse(featurePath);
            var suite = new TestSuite(document.Feature.Name);

            foreach (var scenario in document.Feature.Scenarios)
            {
                if (scenario.Examples.Any())
                    foreach (var row in scenario.Examples.Rows)
                        suite.Add(BuildScenarioTest(scenario, row));
                else
                    suite.Add(BuildScenarioTest(scenario, row: null));
            }

            yield return suite;
        }
    }
}
```

Unity's own coroutine-pumping (what `[UnityTest]` benefits from) is triggered
purely by the **real reflected return type** of the test's backing method —
`WorkItemFactory` checks `testMethod.Method.ReturnType.Type != typeof(IEnumerator)`
and never looks at which attribute is present. So Pickle never needs
`[UnityTest]` on anything; it just needs each dynamically-built `TestMethod`
to point at one real, `IEnumerator`-returning backing method (via NUnit's own
`NUnitTestCaseBuilder.BuildTestMethod`, the same helper `UnityTestAttribute`
itself calls), with each scenario's data riding along as that `TestMethod`'s
`Arguments` — the same mechanism a parameterized `[TestCaseSource]` test
already uses. Built that way, Pickle's generated tests get Unity's real
per-platform frame-pumping for free, with no reimplementation needed.

Each generated test's body runs the scenario's steps in order:

```csharp
IEnumerator RunScenario(Scenario scenario, ScenarioContainer container, StepRegistry registry)
{
    foreach (var step in scenario.AllSteps) // Background steps first, then the scenario's own
    {
        var binding = registry.Match(step.Text);
        var instance = container.Resolve(binding.DeclaringType);
        var args = ExtractArguments(binding.Pattern, step.Text);

        var result = binding.Method.Invoke(instance, args);

        if (result is IEnumerator coroutine)
            yield return coroutine;      // multi-frame step
        // a `void` step already ran synchronously by the time Invoke returns
    }
}
```

For EditMode, the same `IEnumerator`-based step API is supported, driven
by Unity's `EditorApplication.update` ticks rather than the player loop
— but EditMode has **no running game loop**: physics doesn't simulate
and animations don't advance, Play Mode or not. A step that yields
waiting for an animation or physics to settle will not do what it does
in PlayMode; it will either pass immediately (nothing contradicts it) or
spin until the `Eventually` timeout (nothing ever makes it true). This
is a real constraint, not a formatting detail: scenarios that depend on
physics or animation **must** live under `Tests/PlayMode`. EditMode's
`IEnumerator` support exists for things that genuinely progress without
a game loop — waiting on an async editor/asset operation, or polling a
non-simulated value — not for frame-based engine simulation. Since mode
is already derived from folder location, this is a documentation/
guidance point for whoever writes the scenario, not a new mechanism.

### Step method shape and multi-frame waiting

Step methods return `void` for instant checks/actions, or `IEnumerator`
for anything that needs to wait across frames:

```csharp
public class InventorySteps
{
    readonly PlayerContext _player;

    public InventorySteps(PlayerContext player) => _player = player;

    [Given(@"the player has (\d+) gold")]
    public void GivenPlayerHasGold(int amount) => _player.Gold = amount;

    [When(@"the player picks up a gold coin")]
    public IEnumerator WhenPlayerPicksUpCoin()
    {
        _player.Instance.Interact();
        yield return null; // let pickup animation/physics settle a frame
    }

    [Then(@"the player's gold count is (\d+)")]
    public void ThenGoldCountIs(int expected) => Assert.AreEqual(expected, _player.Gold);
}
```

A built-in step covers the common "wait until this becomes true" case so
most authors never hand-roll a polling loop:

```csharp
[Then(@"eventually (.*) within (\d+) seconds?")]
public IEnumerator Eventually(string innerStepText, int timeoutSeconds, StepRegistry registry, ScenarioContainer container)
{
    var deadline = Time.time + timeoutSeconds;
    Exception lastFailure = null;

    while (Time.time < deadline)
    {
        var binding = registry.Match(innerStepText);
        try
        {
            binding.Method.Invoke(container.Resolve(binding.DeclaringType),
                ExtractArguments(binding.Pattern, innerStepText));
            yield break; // inner step passed
        }
        catch (AssertionException ex)
        {
            lastFailure = ex;
            yield return null; // try again next frame
        }
    }

    throw lastFailure ?? new TimeoutException(
        $"'{innerStepText}' did not become true within {timeoutSeconds}s");
}
```

### Scenario-scoped state (constructor injection)

A fresh, tiny DI container is built at the start of every scenario. Any
POCO type used as a step class's constructor parameter is resolved
(recursively, for its own dependencies) and cached for the lifetime of
that one scenario, then discarded. This is what lets `GivenPlayerHasGold`
in one step class and `ThenGoldCountIs` in another share the same
`PlayerContext` instance, while guaranteeing the next scenario starts
with a brand-new one — isolation between scenarios, natural data flow
within one.

```csharp
class ScenarioContainer
{
    readonly Dictionary<Type, object> _instances = new();

    public object Resolve(Type type)
    {
        if (_instances.TryGetValue(type, out var existing))
            return existing;

        var ctor = type.GetConstructors().Single();
        var args = ctor.GetParameters()
            .Select(p => Resolve(p.ParameterType))
            .ToArray();

        var instance = Activator.CreateInstance(type, args);
        _instances[type] = instance;
        return instance;
    }
}
```

### Test identity

Each generated test's name is derived from the Scenario's title, plus —
for a Scenario Outline — the actual Examples row's column values (not
the row's index). A numeric suffix is appended only to disambiguate two
rows that are otherwise identical. This keeps test identity stable
across reordering/inserting rows and across CI runs, which matters the
moment anyone wants per-test history or to rerun only failures — neither
of which is a Phase 1 goal, but getting naming right now costs nothing
and avoids a rename later.

### Tags

Tags (`@smoke`, `@wip`, etc.) are available for categorization and CI
filtering only — they map to NUnit `[Category]` and nothing else. They
play no role in EditMode/PlayMode selection.

### Reporting

A pretty, Cucumber-"pretty"-formatter-style report (feature → scenario →
each step with its pass/fail) is written to a text file as a build/CI
artifact, in addition to whatever Unity's own Test Runner and NUnit XML
already provide. Deliberately simple for Phase 1; format can evolve
without changing anything upstream of the reporter.

## What's left to the builder

These are reasonable implementation calls that don't change the shape of
the design above; the builder should make them and note the choice:

- **Step pattern syntax**: support Cucumber Expressions (e.g.
  `{int}`, `{word}`, `{string}`) compiled down to regex internally, with
  raw regex still accepted — this is current best practice
  (Reqnroll does the same) and is friendlier for QA than hand-written
  regex, at no cost to the matching mechanism described above.
- **Background steps, data tables, doc strings**: standard Gherkin
  features already present in the official parser's AST; wire them
  through (Background steps prepended to each scenario's step list, data
  tables/doc strings passed as an extra typed argument to the matched
  step method). No new design needed, just plumbing.
- **Before/After hooks** (scenario, feature): standard capability,
  discovered the same way step bindings are (attribute + reflection),
  run outside the per-step loop. Follows the same `void`/`IEnumerator`
  convention as steps — a hook that needs to load a scene or wait a
  frame is exactly as plausible as a step that does.
- **Optional assembly/asmdef-scoped step scanning**: a lever to restrict
  which assemblies are scanned for a given feature set, as a mitigation
  if two unrelated modules ever register colliding step patterns. Not
  needed for an initial release; add if it comes up.
- **IL2CPP groundwork**: no action needed now, but when that milestone
  starts, expect to need `[Preserve]`/`link.xml` entries (or a build-time
  static manifest, plausibly built with the already-present Mono.Cecil
  dependency) so Unity's IL stripper doesn't remove step methods that
  are only ever referenced via reflection. Flagging so it isn't a
  surprise later.
- **Feature-file discovery outside the Editor**: `AssetDatabase` doesn't
  exist in a built test player. When on-device PlayMode testing becomes
  real work, this needs a build-time step that collects `.feature` files
  into something loadable at runtime (e.g. `Resources`). Not needed for
  Phase 1 (Editor-only).
- **Exact exception/report message formatting**: cosmetic, builder's
  call.
- **Shipping the per-assembly trigger class**: whether Pickle's installer/
  template tooling drops the one-time `[GherkinSuite]` marker class into
  a new `Tests/EditMode`/`Tests/PlayMode` assembly automatically (e.g. a
  menu command) or documents it as a one-line manual step. Either way
  it's a one-time, per-assembly setup action, not a per-feature one.
