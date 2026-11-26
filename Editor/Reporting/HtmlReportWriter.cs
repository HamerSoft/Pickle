using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>
    /// Formats recorded scenario results as one self-contained HTML document - no external CSS/JS/image
    /// references, every attachment inlined as a base64 data URI - and can write that document to disk.
    /// Mirrors <see cref="PrettyReportWriter"/>'s shape (<see cref="Format"/>/<see cref="WriteToFile"/>).
    /// </summary>
    public static class HtmlReportWriter
    {
        private static readonly Dictionary<PickleStepStatus, string> ColorsByStatus = new()
        {
            [PickleStepStatus.Passed] = "#2e7d32",
            [PickleStepStatus.Failed] = "#c62828",
            [PickleStepStatus.Skipped] = "#757575",
            [PickleStepStatus.Undefined] = "#f9a825",
        };

        /// <summary>Formats every scenario's feature name, test name, and per-step status/attachments as one
        /// self-contained HTML document.</summary>
        public static string Format(IReadOnlyList<PickleScenarioResult> results)
        {
            var builder = new StringBuilder();
            builder.AppendLine("<!DOCTYPE html>");
            builder.AppendLine("<html><head><meta charset=\"utf-8\"><title>Pickle report</title>");
            builder.AppendLine("<style>");
            builder.AppendLine("body{font-family:Arial,Helvetica,sans-serif;background:#fafafa;color:#212121;margin:16px}");
            builder.AppendLine(".feature{margin-bottom:24px}");
            builder.AppendLine(".feature-name{font-size:18px;font-weight:bold}");
            builder.AppendLine(".scenario{margin:8px 0 8px 16px;padding:8px;border-left:4px solid #9e9e9e;background:#fff}");
            builder.AppendLine(".scenario-name{font-weight:bold}");
            builder.AppendLine(".status{display:inline-block;padding:1px 6px;border-radius:3px;color:#fff;font-size:12px}");
            builder.AppendLine(".step{margin:4px 0 4px 16px}");
            builder.AppendLine(".failure-message{margin:2px 0 2px 32px;color:#c62828;font-family:monospace}");
            builder.AppendLine(".attachments{margin:4px 0 4px 32px}");
            builder.AppendLine(".attachments img{max-width:480px;display:block;margin:4px 0}");
            builder.AppendLine("</style></head><body>");

            if (results != null)
            {
                foreach (var scenario in results)
                    AppendScenario(builder, scenario);
            }

            builder.AppendLine("</body></html>");
            return builder.ToString();
        }

        /// <summary>Formats <paramref name="results"/> and writes the HTML to <paramref name="filePath"/>,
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

        private static void AppendScenario(StringBuilder builder, PickleScenarioResult scenario)
        {
            builder.Append("<div class=\"feature\"><div class=\"feature-name\">Feature: ")
                .Append(Encode(scenario.FeatureName)).AppendLine("</div>");

            var scenarioStatus = scenario.Passed ? PickleStepStatus.Passed : PickleStepStatus.Failed;
            builder.Append("<div class=\"scenario\"><div class=\"scenario-name\">Scenario: ")
                .Append(Encode(scenario.ScenarioTestName)).Append(" ")
                .Append(StatusBadge(scenarioStatus)).AppendLine("</div>");

            if (scenario.Steps != null)
            {
                foreach (var step in scenario.Steps)
                {
                    builder.Append("<div class=\"step\">").Append(StatusBadge(step.Status)).Append(" ")
                        .Append(Encode(step.StepText)).AppendLine("</div>");

                    if (!string.IsNullOrEmpty(step.FailureMessage))
                    {
                        builder.Append("<div class=\"failure-message\">").Append(Encode(step.FailureMessage))
                            .AppendLine("</div>");
                    }

                    AppendAttachments(builder, step.Attachments);
                }
            }

            AppendAttachments(builder, scenario.Attachments);

            builder.AppendLine("</div>"); // .scenario
            builder.AppendLine("</div>"); // .feature
        }

        private static void AppendAttachments(StringBuilder builder, IReadOnlyList<PickleAttachment> attachments)
        {
            if (attachments == null || attachments.Count == 0)
                return;

            builder.AppendLine("<div class=\"attachments\">");
            foreach (var attachment in attachments)
                builder.AppendLine(EmbedAttachment(attachment));
            builder.AppendLine("</div>");
        }

        private static string EmbedAttachment(PickleAttachment attachment)
        {
            // An Attach(bytes, mediaType) call with no name leaves Name null - fall back to the file's own name so
            // the link is never empty (and therefore invisible).
            var displayName = string.IsNullOrEmpty(attachment.Name) ? Path.GetFileName(attachment.Path) : attachment.Name;

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(attachment.Path);
            }
            catch (Exception e)
            {
                // One missing or locked file must not abort the whole report.
                return $"<div class=\"failure-message\">Attachment {Encode(displayName)} could not be read " +
                       $"({Encode(attachment.Path)}): {Encode(e.Message)}</div>";
            }

            var base64 = Convert.ToBase64String(bytes);
            var mediaType = attachment.MediaType ?? "application/octet-stream";
            // Encoded like every other interpolated value: mediaType comes from the public Attach API.
            var dataUri = $"data:{Encode(mediaType)};base64,{base64}";

            return mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                ? $"<img src=\"{dataUri}\" alt=\"{Encode(displayName)}\">"
                : $"<a download=\"{Encode(displayName)}\" href=\"{dataUri}\">{Encode(displayName)}</a>";
        }

        private static string StatusBadge(PickleStepStatus status)
        {
            var color = ColorsByStatus.TryGetValue(status, out var c) ? c : "#9e9e9e";
            return $"<span class=\"status\" style=\"background:{color}\">{Encode(status.ToString())}</span>";
        }

        private static string Encode(string value) => WebUtility.HtmlEncode(value ?? string.Empty);
    }
}
