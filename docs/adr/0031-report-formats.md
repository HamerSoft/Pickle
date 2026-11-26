# 0031. Report formats

**Status:** Accepted
**Date:** 2026-11-25

## Context

Pickle's only report was `PrettyReportWriter`'s plain-text file - readable in a terminal or log
viewer, but not something a human would want to browse for a failure screenshot, and not
something any existing Cucumber tooling (a living-doc viewer, a CI dashboard) could consume at
all. Two gaps followed directly from ADR 0028 (step statuses) and ADR 0029 (attachments) both
landing earlier in this same plan: richer-than-pass/fail statuses and recorded attachment paths
now existed in `PickleScenarioResult`/`PickleStepResult`, but nothing rendered either one as
anything other than a line of text.

Found during the same Cucumber/Reqnroll gap analysis (2026-11-24) that produced group-4; tracked
as board card `add-html-and-cucumber-messages-report-formats`, which declares `depends-on
report-pending-skipped-and-undefined-step-statuses` (ADR 0028) and `depends-on
support-attachments-in-failure-reports` (ADR 0029) - both report formats need a real status
vocabulary and a resolved attachment path to render anything meaningful. One board card, two
tasks (Task 8: HTML; this task, Task 9: Cucumber Messages), one ADR covering both.

## Decision

- Both writers are a second and third consumer of the exact same `ReportAccumulator.Drain()`
  snapshot `PrettyReportWriter` already consumes - no new drain call, no second accumulation
  pass. `PrettyReportCallbacks.RunFinished` calls `ReportAccumulator.Drain()` once and hands that
  one `IReadOnlyList<PickleScenarioResult>` to all three writers (`PrettyReportWriter`,
  `HtmlReportWriter`, `CucumberMessagesReportWriter`), each writing to its own fixed path
  alongside the existing `Logs/pickle-report.txt`: `Logs/pickle-report.html` and
  `Logs/pickle-report.ndjson` respectively.
- Both writers mirror `PrettyReportWriter`'s own shape - `public static string Format(...)` plus
  `public static void WriteToFile(..., string filePath)`, the latter creating the containing
  directory if needed and overwriting any existing file - so a future fourth format (or a test)
  can follow the same two-method pattern without inventing a new one.
- **`HtmlReportWriter`** (Task 8) renders one self-contained HTML document: every feature's
  scenarios, every scenario's steps with a color-coded status badge
  (`PickleStepStatus`-keyed), and every attachment (step- or scenario-level) inlined as a
  base64 `data:` URI - an `<img>` for an `image/*` media type, a download `<a>` otherwise. Fully
  self-contained on purpose: no external CSS/JS/image references, so the file opens correctly
  from a CI artifact with no server and no network access.
- **`CucumberMessagesReportWriter`** (this task) renders NDJSON (one JSON object per line)
  covering a best-effort subset of the Cucumber Messages protocol - `testRunStarted`/`testCase`/
  `testCaseStarted`/`testStepFinished`/`attachment`/`testCaseFinished`/`testRunFinished` - wrapping
  the whole result set in one `testRunStarted` (first line) and one `testRunFinished` (last line),
  and per scenario: one `testCase`/`testCaseStarted` pair, one `testStepFinished` per
  `PickleStepResult` (status upper-cased from `PickleStepStatus` - `PASSED`/`FAILED`/`SKIPPED`/
  `UNDEFINED`, with a `message` field when `FailureMessage` is set), one `attachment` message per
  `PickleAttachment` on either the step or the scenario (`body` base64-encoded via
  `Convert.ToBase64String(File.ReadAllBytes(...))`, `mediaType` from `PickleAttachment.MediaType`,
  the attachment's name in the protocol's own `fileName` field),
  and one `testCaseFinished`. **Not full protocol fidelity** (explicitly out of scope - see the
  design doc's Non-goals): no `source`/`gherkinDocument`/`pickle` envelope triplet, so a strict
  Cucumber Messages consumer that expects those first (rather than treating each envelope
  independently) will reject this stream. The target is a best-effort subset sufficient for a
  living-doc viewer or similar tool that reads `testStepFinished`/`attachment` messages directly,
  not interoperability with the full upstream protocol.
- JSON is hand-built via string interpolation plus one small escaping helper, not
  `System.Text.Json`/`JsonUtility`. Checked first: nothing else in `Editor/Reporting` serializes
  JSON (`JsonUtility` is used elsewhere in the package, in `Editor/Tooling/GherkinSuiteScaffolder.cs`,
  for an unrelated scaffolding concern - no existing convention to follow here), and every message
  shape this writer emits is small and flat (no nested arrays, no polymorphism) - exactly the case
  hand-built strings suit and `JsonUtility`'s `[Serializable]`-class/no-`Dictionary`-support
  constraints would fight. The escaping helper (quote, backslash, control characters, `\n`/`\r`/`\t`)
  is deliberately minimal rather than a general-purpose JSON writer, scoped to exactly what a
  `StepText`/`FailureMessage`/`PickleAttachment.Name`/feature-or-scenario name string can legally
  contain.
- Both writers tolerate a scenario with zero steps and zero attachments (`PickleScenarioResult`'s
  trivial-pass case from ADR 0028) without throwing - `HtmlReportWriter` renders an empty
  `.scenario` div with just its status badge; `CucumberMessagesReportWriter` emits just the
  `testCase`/`testCaseStarted`/`testCaseFinished` triplet with no `testStepFinished` lines.

## Consequences

- A run's result is now browsable as a real HTML page (with attachments visible inline, no
  separate file to open), plus an NDJSON stream shaped after Cucumber Messages, on top of the
  existing plain-text report - all three written from one drain, so none can drift out of sync
  with another about what actually happened in the run. The NDJSON is a best-effort subset
  sufficient to render a readable summary; it has not been verified against any specific real
  Cucumber Messages consumer, and no compatibility with Cucumber-ecosystem tooling is claimed.
- The Cucumber Messages output is NOT a drop-in replacement for an upstream Cucumber Messages
  producer: a consumer that validates the full envelope sequence (source, gherkinDocument, pickle,
  testRunStarted, ...) will reject this stream. Field names follow the real schema where one
  exists (`attachment.fileName`); `testCase` additionally carries `name`/`featureName`, which are
  Pickle-specific extras, not protocol fields (the real `TestCase` has only `id`/`pickleId`/
  `testSteps` - names live on the omitted `pickle`/`gherkinDocument` messages). Documented here and in the writer's own doc
  comment so a future integration attempt starts from an accurate expectation rather than
  rediscovering the gap by trial and error.
- Hand-built JSON means a future message type with real nesting (e.g. a `parameterType` message,
  explicitly out of scope today) would be more naturally served by introducing a real JSON
  library at that point, rather than extending the string-interpolation approach indefinitely -
  deliberately deferred rather than solved speculatively now.

## References

- `docs/superpowers/plans/2026-11-25-group-5-reporting-and-execution-visibility.md`
- `docs/superpowers/specs/2026-11-25-group-5-reporting-and-execution-visibility-design.md`
- Board card: `Pickle/boards/backlog/done/add-html-and-cucumber-messages-report-formats.md`
- `Editor/Reporting/HtmlReportWriter.cs`, `Editor/Reporting/CucumberMessagesReportWriter.cs`,
  `Editor/Reporting/PrettyReportCallbacks.cs` (`RunFinished`'s single `Drain()` call feeding all
  three writers), `Editor/Reporting/ReportAccumulator.cs`
- ADR 0028 (step statuses), ADR 0029 (attachments) - both depended-on by this card
