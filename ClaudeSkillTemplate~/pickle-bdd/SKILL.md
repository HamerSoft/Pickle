---
name: pickle-bdd
description: Use when writing or running Gherkin BDD tests for this Unity project with Pickle - creating or editing a .feature file, adding a Given/When/Then step definition, wiring up a Pickle hook (BeforeScenario/AfterScenario/BeforeStep/AfterStep/BeforeFeature/AfterFeature/BeforeTestRun/AfterTestRun), or when asked to "write a .feature file", "add a Pickle step definition", "add a Pickle hook", or "add a Gherkin test in Unity".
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
