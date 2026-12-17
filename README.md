# Pickle

A Gherkin BDD driver for Unity's native Test Framework.

Pickle parses `.feature` files and turns each scenario into a *real* NUnit
`[Test]`/`[UnityTest]` — discovered, built, and run by Unity's own Test Runner exactly as if a
developer had hand-written it. There is no custom test runner, no separate results format to
reconcile with CI, and no special window to open: Gherkin scenarios just show up in the Test
Runner tree next to your regular tests.

> **Status:** Phase 1 (EditMode/PlayMode in the Editor). IL2CPP / on-device builds and
> AI-agent-driven step implementations are planned for a later phase. See
> [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md#known-accepted-limitations-phase-1) for the
> current, explicitly accepted limitations.
>
> **EditMode vs PlayMode:** use EditMode for deterministic logic/unit-style scenarios (state,
> calculations, rules). Use PlayMode for gameplay/scene/physics/frame-timing behavior. A step may
> return `IEnumerator` in either mode; Pickle yields it back to Unity's own test runner (no custom
> editor coroutine pump), the same `[UnityTest]`-shaped path in both modes.

## Why

- **Real NUnit objects.** Scenarios are built via NUnit's own `IFixtureBuilder`/
  `NUnitTestCaseBuilder` machinery — the same extension point Unity's built-in attributes use —
  so they're indistinguishable from hand-written tests to the Test Runner window, `dotnet test`
  style CI result parsers, and NUnit itself.
- **Frame-pumped steps work like `[UnityTest]`.** A step (or hook) can `yield return` across
  frames; Pickle funnels every coroutine through one pump so exceptions, unwrapping, and disposal
  behave identically everywhere.
- **Scenario-scoped dependency injection.** A fresh container per scenario lets step classes share
  state via constructor injection within a scenario, without leaking into the next one.
- **Cucumber Expressions or raw regex**, your choice, per step pattern.
- **Scenario Outlines**, `Background:`, `Rule:`, data tables, and doc-strings are all supported.
- **`[PickleDisabled("reason")]`** takes a step or hook method — or every one on a class — out of
  service everywhere, with a mandatory reason; a step that would have matched it reports why
  instead of a bare "missing step".
- **A plain-text report** (`<project>/Logs/pickle-report.txt`) is written alongside Unity's own
  editor log on every run, plus a self-contained HTML report (`pickle-report.html`) and a Cucumber
  Messages-style NDJSON stream (`pickle-report.ndjson`), with per-step Passed/Failed/Skipped/Undefined
  statuses and any screenshots or files attached via `IStepContext`/`IScenarioContext.Attach`.
- **A dry-run mode** (`Tools/HamerSoft/Pickle/Dry Run`, or `PickleDryRun.RunAll()` from CI) checks
  every step has a matching definition without running anything.
- **A Feature File Browser** (`Tools/HamerSoft/Pickle/Feature File Browser`) lists every `.feature`
  file in a folder tree, previews the selected one with Gherkin keyword highlighting, and refreshes
  itself as files change on disk. Its Edit/Show-in-Explorer/Neovim buttons open the selected file,
  and a tag filter field lets you set the same `TagExpression` CI reads from `PICKLE_TAG_FILTER` —
  excluded scenarios dim in both the tree and the preview, and the change takes effect the next time
  the Test Runner rebuilds its test list.
- **Agent-facing docs** (`Tools/HamerSoft/Pickle/Scaffold Agent Docs`, or from the CLI:
  `Unity -batchmode -quit -projectPath <path> -executeMethod HamerSoft.Pickle.Editor.Tooling.AgentDocsScaffolder.Scaffold`)
  writes a vendor-neutral `AGENTS.md` section plus a Claude Code skill (`.claude/skills/pickle-bdd/`) into your
  project, so a coding agent can write and run Pickle scenarios on its own.

## Requirements

- Unity 2021.3 or later.
- Works on both of Unity's scripting runtimes: Mono and the newer CoreCLR.
- Depends on `com.unity.nuget.newtonsoft-json` and `com.unity.nuget.mono-cecil` (resolved
  automatically by Package Manager).

## A note on CoreCLR

Unity's CoreCLR runtime changes one thing worth knowing about if you write step or hook
classes with static state: a script recompile no longer resets every static field for free
the way Mono's full domain reload used to. If a step class keeps a static counter, cache, or
flag that you expect to come back empty after editing code, it won't anymore - reset it
yourself (a `[SetUp]`/`[TearDown]`, or a `BeforeScenario`/`AfterScenario` hook, works fine)
rather than relying on a recompile to do it for you.

## Installation

Add the package via Unity's Package Manager using the git URL:

```
https://github.com/HamerSoft/Pickle.git?path=Packages/com.hamersoft.pickle
```

(**Window → Package Manager → + → Install package from git URL…**)

## Quick start

1. **Write a feature file** somewhere under a test assembly's folder, e.g.
   `Tests/PlayMode/Features/GoldPickup.feature`:

   ```gherkin
   Feature: Picking up gold

     Scenario: Walking into a coin adds it to the wallet
       Given the wallet is empty
       When the player walks into a coin
       Then the wallet contains 1 gold
   ```

2. **Write step definitions** anywhere in that same assembly:

   ```csharp
   using HamerSoft.Pickle.Editor.Discovery;

   public class GoldSteps
   {
       [Given("the wallet is empty")]
       public void GivenTheWalletIsEmpty() { /* ... */ }

       [When("the player walks into a coin")]
       public void WhenThePlayerWalksIntoACoin() { /* ... */ }

       [Then("the wallet contains {int} gold")]
       public void ThenTheWalletContainsGold(int amount) { /* ... */ }
   }
   ```

3. **Add one marker class** to the test assembly so Pickle knows to fan its `.feature` files out
   into tests. Select the assembly's folder in the Project window and run
   **Pickle → Add Gherkin Suite Marker** — it generates the one empty class you need:

   ```csharp
   using HamerSoft.Pickle.Editor.Execution;

   [GherkinSuite]
   public class GoldPickupGherkinSuite { }
   ```

4. Open the Test Runner — the scenario shows up as a normal test, ready to run.

A step method can also return `IEnumerator` to pump across multiple frames, just like
`[UnityTest]`:

```csharp
[Then("the sphere rotates to {int} degrees over {float} seconds")]
public IEnumerator ThenTheSphereRotates(int degrees, float seconds)
{
    while (/* still rotating */)
        yield return null;
}
```

## Sample

The **Sphere Demo** sample (import it from the package's **Samples** tab in Package Manager) is a
real Canvas/Button-driven scene: one synchronous step spawns a sphere, and one multi-frame step
waits for it to rotate. It's a complete, working reference for everything above.

## Documentation

- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — how the pipeline fits together, key design
  decisions, and known Phase 1 limitations.
- [`docs/TEST_DISCOVERY.md`](docs/TEST_DISCOVERY.md) — a walkthrough of what happens between
  writing a `.feature` file and seeing a result in the Test Runner window.
- [`docs/CORECLR_SUPPORT.md`](docs/CORECLR_SUPPORT.md) — how Pickle itself handles Unity's
  CoreCLR scripting runtime internally, and what's been verified against it.
- [`docs/UNITY_PARAMETER_TYPES.md`](docs/UNITY_PARAMETER_TYPES.md) — reference for Pickle's
  built-in Unity value-type parameters (`Vector3`, `Color`, `Quaternion`, ...) in a step pattern.
- [`docs/adr/`](docs/adr/README.md) — Architecture Decision Records: not just what the code
  does, but why, what alternatives were considered, and what it costs.

## License

MIT
