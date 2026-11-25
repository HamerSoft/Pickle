using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>
    /// Formats recorded scenario results as newline-delimited JSON (NDJSON), one Cucumber Messages-shaped
    /// envelope per line. This is a best-effort subset of the protocol - <c>testRunStarted</c>/<c>testCase</c>/
    /// <c>testCaseStarted</c>/<c>testStepFinished</c>/<c>attachment</c>/<c>testCaseFinished</c>/
    /// <c>testRunFinished</c> - not full protocol fidelity: there is no <c>source</c>/<c>gherkinDocument</c>/
    /// <c>pickle</c> envelope triplet, so a strict Cucumber Messages consumer that expects those first would
    /// reject this stream (see docs/adr/0031). Mirrors <see cref="PrettyReportWriter"/>/<see cref="HtmlReportWriter"/>'s
    /// shape (<see cref="Format"/>/<see cref="WriteToFile"/>).
    /// </summary>
    public static class CucumberMessagesReportWriter
    {
        /// <summary>Formats every scenario's result as one NDJSON line per envelope, the whole stream wrapped
        /// in a single <c>testRunStarted</c> (first line) and <c>testRunFinished</c> (last line).</summary>
        public static string Format(IReadOnlyList<PickleScenarioResult> results)
        {
            var builder = new StringBuilder();
            AppendLine(builder, $"{{\"testRunStarted\":{{\"timestamp\":{Timestamp()}}}}}");

            var success = true;
            if (results != null)
            {
                for (var i = 0; i < results.Count; i++)
                {
                    var scenario = results[i];
                    if (!scenario.Passed)
                        success = false;
                    AppendScenario(builder, scenario, i + 1);
                }
            }

            AppendLine(builder,
                $"{{\"testRunFinished\":{{\"success\":{(success ? "true" : "false")},\"timestamp\":{Timestamp()}}}}}");
            return builder.ToString();
        }

        /// <summary>Formats <paramref name="results"/> and writes the NDJSON to <paramref name="filePath"/>,
        /// creating the containing directory if needed and overwriting any existing file.</summary>
        public static void WriteToFile(IReadOnlyList<PickleScenarioResult> results, string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(filePath, Format(results));
        }

        private static void AppendScenario(StringBuilder builder, PickleScenarioResult scenario, int scenarioIndex)
        {
            var testCaseId = $"tc-{scenarioIndex}";
            var testCaseStartedId = $"tcs-{scenarioIndex}";

            // "name" and "featureName" are NOT real TestCase fields (the protocol's TestCase carries only id/
            // pickleId/testSteps; a scenario's name lives on its Pickle and a feature's on its GherkinDocument,
            // neither of which this subset emits - see ADR 0031). Kept as Pickle-specific extras so the stream
            // stays readable on its own.

            AppendLine(builder,
                $"{{\"testCase\":{{\"id\":{Str(testCaseId)},\"name\":{Str(scenario.ScenarioTestName)},\"featureName\":{Str(scenario.FeatureName)}}}}}");
            AppendLine(builder,
                $"{{\"testCaseStarted\":{{\"id\":{Str(testCaseStartedId)},\"testCaseId\":{Str(testCaseId)}}}}}");

            if (scenario.Steps != null)
            {
                for (var j = 0; j < scenario.Steps.Count; j++)
                {
                    var step = scenario.Steps[j];
                    var testStepId = $"ts-{scenarioIndex}-{j + 1}";
                    AppendLine(builder, StepFinished(testCaseStartedId, testStepId, step));

                    if (step.Attachments != null)
                        foreach (var attachment in step.Attachments)
                            AppendLine(builder, Attachment(testCaseStartedId, testStepId, attachment));
                }
            }

            if (scenario.Attachments != null)
                foreach (var attachment in scenario.Attachments)
                    AppendLine(builder, Attachment(testCaseStartedId, null, attachment));

            AppendLine(builder, $"{{\"testCaseFinished\":{{\"testCaseStartedId\":{Str(testCaseStartedId)}}}}}");
        }

        private static string StepFinished(string testCaseStartedId, string testStepId, PickleStepResult step)
        {
            var status = StatusName(step.Status);
            var message = string.IsNullOrEmpty(step.FailureMessage)
                ? string.Empty
                : $",\"message\":{Str(step.FailureMessage)}";
            return
                $"{{\"testStepFinished\":{{\"testCaseStartedId\":{Str(testCaseStartedId)},\"testStepId\":{Str(testStepId)},\"testStepResult\":{{\"status\":{Str(status)}{message}}}}}}}";
        }

        private static string Attachment(string testCaseStartedId, string testStepId, PickleAttachment attachment)
        {
            string body, mediaType, contentEncoding;
            try
            {
                body = Convert.ToBase64String(File.ReadAllBytes(attachment.Path));
                mediaType = attachment.MediaType ?? "application/octet-stream";
                contentEncoding = "BASE64";
            }
            catch (Exception e)
            {
                // One missing or locked file must not abort the whole report: emit a plain-text placeholder
                // attachment in its place instead.
                body = $"Pickle: attachment file could not be read ({attachment.Path}): {e.Message}";
                mediaType = "text/plain";
                contentEncoding = "IDENTITY";
            }

            var stepField = testStepId == null ? string.Empty : $",\"testStepId\":{Str(testStepId)}";
            // "fileName" is the protocol's own Attachment field for the user-supplied attachment name.
            return
                $"{{\"attachment\":{{\"testCaseStartedId\":{Str(testCaseStartedId)}{stepField},\"fileName\":{Str(attachment.Name)},\"mediaType\":{Str(mediaType)},\"contentEncoding\":{Str(contentEncoding)},\"body\":{Str(body)}}}}}";
        }

        private static string StatusName(PickleStepStatus status) => status switch
        {
            PickleStepStatus.Passed => "PASSED",
            PickleStepStatus.Failed => "FAILED",
            PickleStepStatus.Skipped => "SKIPPED",
            PickleStepStatus.Undefined => "UNDEFINED",
            _ => "UNKNOWN",
        };

        private static string Timestamp() => "{\"seconds\":0,\"nanos\":0}";

        private static void AppendLine(StringBuilder builder, string line) => builder.Append(line).Append('\n');

        /// <summary>Quotes and JSON-escapes <paramref name="value"/>, or returns the bare <c>null</c> literal.</summary>
        private static string Str(string value)
        {
            if (value == null)
                return "null";

            var builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (c < ' ')
                            builder.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            builder.Append(c);
                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }
    }
}
