namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// The tool-neutral <c>AGENTS.md</c> section body <see cref="AgentDocsScaffolder"/> writes
    /// into a consumer project. The Claude Code skill's content no longer lives here - it ships
    /// as real markdown files under <c>ClaudeSkillTemplate~/pickle-bdd/</c> and is copied by
    /// <see cref="AgentDocsWriter.CopySkillFiles"/> instead (see ADR 0040).
    /// </summary>
    public static class AgentDocsContent
    {
        public const string AgentsSectionBody =
@"## Pickle: Gherkin BDD tests for this Unity project

This project uses [Pickle](https://github.com/HamerSoft/Pickle), a Gherkin BDD driver for
Unity's native Test Framework. A `.feature` file's scenarios become real NUnit `[Test]`/
`[UnityTest]` objects, discovered and run by Unity's own Test Runner - no custom runner, no
separate results format. Works on both Mono and CoreCLR. Supports EditMode (logic/unit-style
scenarios in an Editor-only test assembly) and PlayMode (gameplay/scene/physics behavior). An
`IEnumerator` step is pumped by Unity's own test runner in both modes (no custom editor coroutine
pump) - keep EditMode scenarios deterministic and free of runtime-loop assumptions.

When you add or change gameplay/player-facing behavior, add or update a `.feature` scenario
covering it - the same way you'd add a unit test, even if nobody asked for BDD coverage by
name.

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
    }
}
