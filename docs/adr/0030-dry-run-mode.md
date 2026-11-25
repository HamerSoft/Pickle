# 0030. Dry-run mode

**Status:** Accepted
**Date:** 2026-11-25

## Context

There was no way to check that every step across a project's `.feature` files resolves to a
bound step definition without actually running the scenarios. Cucumber's `--dry-run` does
exactly this - a cheap CI check ("did anyone forget to implement a step, or typo a Cucumber
Expression") that needs no Play Mode and runs in seconds. Pickle already did the equivalent
matching work internally (`StepRegistry.Match`, `MissingStepSnippetGenerator`) every time a
scenario actually ran - this card was mostly about exposing that existing matching pass as a
standalone check.

Found while comparing Pickle against Cucumber/Reqnroll (gap analysis, 2026-11-24); tracked as
board card `add-a-dry-run-mode`, which declares `depends-on
report-pending-skipped-and-undefined-step-statuses` (ADR 0028) - `PickleMissingStepException`'s
snippet-generation path is shared between a real run and a dry run, and `Undefined` being its
own status (rather than a generic failure) is what lets a dry-run report and a future report
format tell "nobody wrote this step" apart from "the step broke" without re-parsing message text.

This card split into two tasks: Task 6 built `PickleDryRun.Run(Assembly)`, the single-assembly
matching pass; this task adds `RunAll()`, the parameterless aggregation entry point, and the
`Tools` menu item/CI hook that calls it.

## Decision

- `PickleFeatureRun.For(Assembly)` (`Editor/Execution/GherkinSuiteAttribute.cs`), previously
  `private`, widened to `internal` (assembly-scoped, not a public API change) so
  `PickleDryRun.Run` resolves its `StepRegistry` through it rather than duplicating its setup.
  This matters: production's real setup scans `StepAssembliesFor(testAssembly)` - the test
  assembly **plus Pickle's own built-in-steps assembly** - and pre-scans every `[ParameterType]`
  definition across both before any step scanning. An independent, minimal registry build would
  misreport a built-in step as `Undefined` and would race custom `[ParameterType]` patterns if
  dry-run is the first thing in the process to touch them - exactly the primary CI use case
  (validating feature files before any real test run). Reusing `For` directly also means a dry
  run immediately before or after a real test run costs nothing extra: same cache, same instance.
- `Run(testAssembly)` walks `FeatureFileLocator.FindFeatureFiles(testAssembly)` ->
  `GherkinDocumentLoader.Load` -> `feature.Scenarios` -> `ScenarioStepListBuilder.Build` -> every
  case's steps, calling the resolved registry's `Match(step.Text)` for each - the same exception
  types a real run already catches, including setting `.Snippet` on a
  `PickleMissingStepException` via the same `MissingStepSnippetGenerator.Generate` call
  `ScenarioRunner` already makes. Never executes a step, never resolves a container, never
  touches hooks. A `.feature` file that fails to parse is caught per-file, exactly where
  `GherkinSuiteAttribute.BuildFrom` already catches `PickleParseException` for the same reason
  (one malformed file must not abort the whole pass), and recorded as a feature-level
  `PickleDryRunFailure` (`ScenarioName`/`StepText` both null) before moving to the next file.
- `RunAll()` enumerates `AppDomain.CurrentDomain.GetAssemblies()`, skipping dynamic assemblies and
  any whose `GetTypes()` throws `ReflectionTypeLoadException` (a handful of Editor-context
  assemblies can't always be reflected over cleanly), keeps only those containing a type carrying
  `[GherkinSuite]` (`IsDefined(..., inherit: false)`, mirroring the attribute's own
  `Inherited = false`), and aggregates `Run` across each into one combined `PickleDryRunReport`.
  This is the one method both a `Tools` menu item and a CI `-executeMethod` script call, since
  Unity's `-executeMethod` has no way to pass a `System.Reflection.Assembly` from the command
  line - the CI-facing entry point has to be parameterless, and discovering assemblies by their
  `[GherkinSuite]` marker is the same mechanism NUnit's own `IFixtureBuilder` pipeline already
  relies on to find them.
- `[MenuItem("Tools/HamerSoft/Pickle/Dry Run")]` (`Editor/Tooling/DryRunMenu.cs`, new, alongside
  the existing Feature File Browser item at the same menu root) calls `PickleDryRun.RunAll()` and
  prints a summary to the Console - a `Debug.LogError` per failure (feature/scenario/step and
  message, or the parse-error message for a feature-level failure) - matching the project's
  existing `Debug.LogError`-for-visibility precedent rather than opening a new window.
- `RunAll()` returns a result rather than calling `EditorApplication.Exit` itself, leaving a CI
  script's own `-executeMethod` wrapper to decide the process exit code - keeping `PickleDryRun`
  decoupled from any one CI convention.

## Consequences

- A project's `.feature` files can now be validated for unbound steps in CI, or on demand from
  the `Tools` menu, with zero Play Mode and zero scenario execution - catching a typo'd step
  text or a forgotten step definition in seconds, before any real test run.
- `RunAll()`'s reflection-based discovery means it needs no configuration or list of known test
  assemblies to stay correct - adding a new test assembly with its own `[GherkinSuite]` marker
  is automatically picked up, the same way NUnit's own fixture-building pipeline already finds it.
- `PickleDryRun` stays fully decoupled from any one CI convention: it reports, it never exits the
  process, so a CI script's own wrapper decides pass/fail handling and exit codes.

## References

- `docs/superpowers/plans/2026-11-25-group-5-reporting-and-execution-visibility.md`
- `docs/superpowers/specs/2026-11-25-group-5-reporting-and-execution-visibility-design.md`
- Board card: `Pickle/boards/backlog/done/add-a-dry-run-mode.md`
- `Editor/Execution/PickleDryRun.cs` (`Run`, `RunAll`, `PickleDryRunReport`,
  `PickleDryRunFailure`), `Editor/Execution/GherkinSuiteAttribute.cs` (`PickleFeatureRun.For`,
  widened to `internal`), `Editor/Tooling/DryRunMenu.cs` (the `Tools/HamerSoft/Pickle/Dry Run`
  menu item)
