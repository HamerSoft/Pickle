# Architecture Decision Records

A record of the decisions behind Pickle's design - not just what the code does (see
[`../ARCHITECTURE.md`](../ARCHITECTURE.md) for that), but why it does it that way, what
alternatives were on the table, and what it costs.

Each ADR uses the standard four-part format: **Context** (the situation forcing a decision),
**Decision** (what was chosen), **Consequences** (what that costs or enables), plus
**References** back to the design doc, plan, PR, or board card the decision came from.

New ADRs are numbered sequentially and never renumbered or deleted - a superseded decision gets
a new ADR that supersedes it, with the old one's Status updated to say so, so the history stays
intact.

**Scope:** an ADR records a decision about Pickle itself - its runtime behavior, its public
API, its architecture, or a hard constraint on how it's built (e.g. UI Toolkit only). Decisions
about how the *work* gets done - review practices, how progress gets tracked - are a different
kind of record and don't belong here.

| # | Title | Status |
|---|-------|--------|
| [0001](0001-support-mono-and-coreclr.md) | Support both Mono and CoreCLR; verify every change against both | Accepted |
| [0002](0002-vendor-and-fully-use-upstream-libraries.md) | Vendor official upstream libraries and use their full capability | Accepted |
| [0003](0003-real-nunit-test-objects.md) | Generate real NUnit test objects, not a custom runner | Accepted |
| [0004](0004-single-coroutine-runner.md) | Funnel all multi-frame execution through one coroutine runner | Accepted |
| [0005](0005-scenario-scoped-di.md) | Scenario-scoped DI instead of global/static step state | Accepted |
| [0006](0006-flatten-the-document-model.md) | Flatten the Gherkin document model | Accepted |
| [0007](0007-isolate-bad-features-to-one-failing-test.md) | Isolate a bad feature file/outline to one failing test | Partially superseded by [0019](0019-leave-unmatched-scenario-outline-placeholders-literal.md) |
| [0008](0008-asmdef-enforced-editor-only-exclusion.md) | Enforce Editor-only exclusion via asmdef, not folder convention | Accepted |
| [0009](0009-generic-scanners-stay-generic.md) | Keep generic scanners generic; filter test-only fixtures only at the production call site | Accepted |
| [0010](0010-mandatory-reason-to-disable-a-step-or-hook.md) | Require a mandatory, surfaced reason to disable a step/hook | Accepted |
| [0011](0011-composition-over-inheritance-for-shared-scan-logic.md) | Prefer composition over inheritance for shared behavior between sibling types | Accepted |
| [0012](0012-exception-message-as-the-single-failure-surface.md) | Thread failure detail through `Exception.Message` once, not per reporting surface | Accepted |
| [0013](0013-ui-toolkit-only-for-editor-windows.md) | New Editor windows are UI Toolkit only, no legacy IMGUI | Accepted |
| [0014](0014-tag-scoped-hooks.md) | Tag-scoped BeforeScenario/AfterScenario hooks | Accepted |
| [0015](0015-custom-parameter-types.md) | Support registering custom Cucumber Expression parameter types | Accepted |
| [0016](0016-step-level-hooks.md) | BeforeStep/AfterStep hooks | Accepted |
| [0017](0017-feature-scoped-hooks.md) | Feature-scoped hooks and a feature-level DI tier | Accepted |
| [0018](0018-data-table-conversion.md) | Support converting a step's data table to a typed object or list | Partially superseded by [0022](0022-automatic-data-table-binding.md) |
| [0019](0019-leave-unmatched-scenario-outline-placeholders-literal.md) | Leave unmatched Scenario Outline placeholders as literal text | Partially superseded by [0034](0034-exclude-rule-level-background-from-outline-substitution.md) |
| [0020](0020-auto-convert-enum-nullable-and-guid-arguments.md) | Auto-convert enum, Nullable<T>, and Guid step/table arguments | Accepted |
| [0021](0021-anonymous-and-additional-numeric-parameter-types.md) | Add the anonymous ({}) and long/double/byte built-in parameter types | Partially superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md) |
| [0022](0022-automatic-data-table-binding.md) | Automatically bind a step's data table to a typed trailing parameter | Accepted |
| [0023](0023-data-table-diff-and-assertion-helpers.md) | Data table diff and assertion helpers | Accepted |
| [0024](0024-hook-ordering.md) | Order every hook attribute, ascending within its own tier | Accepted |
| [0025](0025-scenario-context.md) | Expose IScenarioContext to every hook tier | Accepted |
| [0026](0026-tag-expressions-for-hooks-and-filtering.md) | and/or/not/parens tag expressions for hooks and CI scenario filtering | Accepted |
| [0027](0027-run-wide-hooks-and-run-container.md) | BeforeTestRun/AfterTestRun hooks and a run-scoped DI tier | Accepted |
| [0028](0028-step-statuses.md) | Step statuses: Passed, Failed, Skipped, Undefined | Accepted |
| [0029](0029-attachments.md) | Attach files and screenshots to a step or scenario | Accepted |
| [0030](0030-dry-run-mode.md) | Dry-run mode: check step bindings without executing scenarios | Accepted |
| [0031](0031-report-formats.md) | HTML and Cucumber Messages (NDJSON) report formats | Accepted |
| [0032](0032-feature-less-files-are-valid-input.md) | Feature-less feature files are valid input, not a parse error | Accepted |
| [0033](0033-preserve-and-bind-doc-string-media-type.md) | Preserve and bind a doc string's media type | Accepted |
| [0034](0034-exclude-rule-level-background-from-outline-substitution.md) | Exclude Rule-level Background steps from Scenario Outline placeholder substitution | Accepted |
| [0035](0035-unity-parameter-type-recipes.md) | Unity value-type Cucumber Expression parameter type recipes | Partially superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md) |
| [0036](0036-unity-parameter-types-as-a-sample.md) | Ship Unity parameter types as an importable sample, registered via ParameterTypes.Register<T> | Superseded by [0037](0037-unity-value-types-as-built-in-parameter-types.md) |
| [0037](0037-unity-value-types-as-built-in-parameter-types.md) | Unity value types are true built-in Cucumber Expression parameter types | Accepted |
| [0038](0038-scaffold-agent-docs-and-claude-code-skill.md) | Scaffold agent-facing docs and a Claude Code skill into consumer projects | Partially superseded by [0040](0040-skill-template-files-on-disk.md) |
| [0039](0039-scaffold-agent-docs-cli-entry-point.md) | Make Scaffold Agent Docs CLI-invocable; throw on ambiguous AGENTS.md instead of logging | Accepted |
| [0040](0040-skill-template-files-on-disk.md) | Move the Claude Code skill's content from C# strings to real `.md` files on disk | Accepted |
