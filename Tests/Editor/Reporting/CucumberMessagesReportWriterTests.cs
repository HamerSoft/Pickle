using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class CucumberMessagesReportWriterTests
    {
        /// <summary>
        /// A tiny, strict, from-scratch JSON parser (objects/strings/numbers/bool/null only - no arrays, since
        /// nothing <see cref="CucumberMessagesReportWriter"/> ever emits one) used purely to independently
        /// verify its NDJSON output structurally. Deliberately shares no code with the writer's own string-
        /// escaping helper, so a bug there can't also hide from this: a substring check (<c>StringAssert.Contains</c>)
        /// would pass on a line with a corrupted sibling field or an unbalanced brace elsewhere in the same
        /// line; this parser throws on exactly that.
        /// </summary>
        private static class MiniJson
        {
            public static Dictionary<string, object> ParseObject(string json)
            {
                var i = 0;
                var value = (Dictionary<string, object>)ParseValue(json, ref i);
                SkipWhitespace(json, ref i);
                if (i != json.Length)
                    throw new FormatException($"Unexpected trailing content at index {i} in: {json}");
                return value;
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length) throw new FormatException("Unexpected end of input");
                var c = s[i];
                if (c == '{') return ParseObjectValue(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't') { Expect(s, ref i, "true"); return true; }
                if (c == 'f') { Expect(s, ref i, "false"); return false; }
                if (c == 'n') { Expect(s, ref i, "null"); return null; }
                if (c == '-' || char.IsDigit(c)) return ParseNumber(s, ref i);
                throw new FormatException($"Unexpected character '{c}' at index {i}");
            }

            private static Dictionary<string, object> ParseObjectValue(string s, ref int i)
            {
                Expect(s, ref i, "{");
                var result = new Dictionary<string, object>();
                SkipWhitespace(s, ref i);
                if (Peek(s, i) == '}') { i++; return result; }
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    var key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    Expect(s, ref i, ":");
                    var value = ParseValue(s, ref i);
                    result[key] = value;
                    SkipWhitespace(s, ref i);
                    var next = Peek(s, i);
                    if (next == ',') { i++; continue; }
                    if (next == '}') { i++; break; }
                    throw new FormatException($"Expected ',' or '}}' at index {i}");
                }
                return result;
            }

            private static string ParseString(string s, ref int i)
            {
                Expect(s, ref i, "\"");
                var sb = new StringBuilder();
                while (true)
                {
                    if (i >= s.Length) throw new FormatException("Unterminated string");
                    var c = s[i++];
                    if (c == '"') break;
                    if (c == '\\')
                    {
                        if (i >= s.Length) throw new FormatException("Unterminated escape sequence");
                        var esc = s[i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (i + 4 > s.Length) throw new FormatException("Invalid unicode escape");
                                sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                                i += 4;
                                break;
                            default: throw new FormatException($"Invalid escape character '\\{esc}'");
                        }
                    }
                    else if (c < ' ')
                    {
                        throw new FormatException("Unescaped control character in string");
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return sb.ToString();
            }

            private static double ParseNumber(string s, ref int i)
            {
                var start = i;
                if (Peek(s, i) == '-') i++;
                while (i < s.Length && char.IsDigit(s[i])) i++;
                if (Peek(s, i) == '.') { i++; while (i < s.Length && char.IsDigit(s[i])) i++; }
                if (Peek(s, i) == 'e' || Peek(s, i) == 'E')
                {
                    i++;
                    if (Peek(s, i) == '+' || Peek(s, i) == '-') i++;
                    while (i < s.Length && char.IsDigit(s[i])) i++;
                }
                return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
            }

            private static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
            }

            private static void Expect(string s, ref int i, string token)
            {
                if (i + token.Length > s.Length || s.Substring(i, token.Length) != token)
                    throw new FormatException($"Expected '{token}' at index {i}");
                i += token.Length;
            }
        }

        /// <summary>Splits <paramref name="formatted"/> into its NDJSON lines and parses every single one with
        /// <see cref="MiniJson"/> - throws (failing the calling test) if any line is not one complete, valid
        /// JSON object, not just spot-checking a substring of one line.</summary>
        private static List<Dictionary<string, object>> ParseAllLines(string formatted)
        {
            var lines = formatted.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            return lines.Select(MiniJson.ParseObject).ToList();
        }

        private static Dictionary<string, object> FirstEnvelopeNamed(
            IEnumerable<Dictionary<string, object>> parsedLines, string key) =>
            (Dictionary<string, object>)parsedLines.First(d => d.ContainsKey(key))[key];

        [Test]
        public void Format_EmitsOneJsonObjectPerLine_CoveringRunAndStepEnvelopes()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult> { new("a step", PickleStepStatus.Passed, null) }
            };

            var formatted = CucumberMessagesReportWriter.Format(new[] { result });
            var rawLines = formatted.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.IsTrue(rawLines.Length >= 5); // testRunStarted, testCase, testCaseStarted, testStepFinished, testCaseFinished, testRunFinished
            Assert.IsTrue(rawLines.All(l => l.TrimStart().StartsWith("{")));

            // Every line must be independently parseable as one complete, valid JSON object - not just
            // "starts with {" - and the first/last envelope keys verified structurally (parsed key lookup),
            // not via a substring search of the raw line.
            var parsed = ParseAllLines(formatted);
            Assert.AreEqual(parsed.Count, rawLines.Length);
            CollectionAssert.Contains(parsed[0].Keys, "testRunStarted");
            CollectionAssert.Contains(parsed[^1].Keys, "testRunFinished");

            var stepResult = (Dictionary<string, object>)FirstEnvelopeNamed(parsed, "testStepFinished")["testStepResult"];
            Assert.AreEqual("PASSED", stepResult["status"]);
        }

        [Test]
        public void Format_AnUndefinedStep_MapsToTheUndefinedStatus()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult> { new("a step", PickleStepStatus.Undefined, "no step definition found") }
            };

            var formatted = CucumberMessagesReportWriter.Format(new[] { result });
            var parsed = ParseAllLines(formatted); // throws on any malformed line

            var stepResult = (Dictionary<string, object>)FirstEnvelopeNamed(parsed, "testStepFinished")["testStepResult"];
            Assert.AreEqual("UNDEFINED", stepResult["status"]);
            Assert.AreEqual("no step definition found", stepResult["message"]);
        }

        [Test]
        public void Format_AScenarioWithNoStepsAndNoAttachments_StillProducesValidOutput()
        {
            var result = new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() };

            string formatted = null;
            Assert.DoesNotThrow(() => formatted = CucumberMessagesReportWriter.Format(new[] { result }));

            var parsed = ParseAllLines(formatted); // every line, including the no-step scenario's own, must parse
            Assert.IsTrue(parsed.Count > 0);
            CollectionAssert.Contains(parsed[0].Keys, "testRunStarted");
            CollectionAssert.Contains(parsed[^1].Keys, "testRunFinished");
        }

        [Test]
        public void Format_AStepWithAnAttachment_EmitsAnAttachmentMessage_WithItsBase64Body()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "cm-writer-test.txt");
            var originalBytes = new byte[] { 1, 2, 3 };
            System.IO.File.WriteAllBytes(path, originalBytes);
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null, new[] { new PickleAttachment("note", "text/plain", path) }),
                }
            };

            var formatted = CucumberMessagesReportWriter.Format(new[] { result });
            var parsed = ParseAllLines(formatted); // throws on any malformed line

            var attachment = FirstEnvelopeNamed(parsed, "attachment");
            Assert.AreEqual("text/plain", attachment["mediaType"]);
            var decoded = Convert.FromBase64String((string)attachment["body"]);
            Assert.AreEqual(originalBytes, decoded);
        }

        [Test]
        public void Format_EscapesQuotesBackslashesAndNewlinesInEmittedStrings_AndRoundTripsThemExactly()
        {
            // The one piece of non-trivial logic in the writer (Str()'s escaping) - exercised here with a
            // failure message and an attachment name that each embed a double quote, a backslash, and a
            // newline, the three characters most likely to corrupt NDJSON structure if escaping has an
            // off-by-one or wrong-order bug. Every line must still parse, and - the real proof the escaping is
            // correct, not just "present" - decoding the field back out must reproduce the exact original string.
            var failureMessage = "boom: \"quoted\" \\slash\\ and\nnewline\ttab";
            var attachmentName = "na\"me\\with\nspecial chars";
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "cm-writer-escape-test.txt");
            System.IO.File.WriteAllBytes(path, new byte[] { 9, 8, 7 });

            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Failed, failureMessage,
                        new[] { new PickleAttachment(attachmentName, "text/plain", path) }),
                }
            };

            var formatted = CucumberMessagesReportWriter.Format(new[] { result });
            var parsed = ParseAllLines(formatted); // throws if the escaping broke any line's JSON structure

            var stepResult = (Dictionary<string, object>)FirstEnvelopeNamed(parsed, "testStepFinished")["testStepResult"];
            Assert.AreEqual(failureMessage, stepResult["message"]);

            var attachment = FirstEnvelopeNamed(parsed, "attachment");
            Assert.AreEqual(attachmentName, attachment["fileName"]);
        }

        [Test]
        public void Format_AnAttachmentsName_IsEmittedAsTheProtocolsFileNameField()
        {
            // The real Cucumber Messages Attachment schema names this field "fileName" ("Suggested file name of
            // the attachment"); "testStepName" is not a protocol field.
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "cm-writer-filename-test.txt");
            System.IO.File.WriteAllBytes(path, new byte[] { 1 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null, new[] { new PickleAttachment("note", "text/plain", path) }),
                }
            };

            var attachment = FirstEnvelopeNamed(ParseAllLines(CucumberMessagesReportWriter.Format(new[] { result })), "attachment");

            Assert.AreEqual("note", attachment["fileName"]);
            CollectionAssert.DoesNotContain(attachment.Keys, "testStepName");
        }

        [Test]
        public void Format_AnAttachmentWhoseFileIsMissing_DoesNotThrow_AndStillEmitsTheRestOfTheScenario()
        {
            var missing = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "cm-writer-missing-" + Guid.NewGuid() + ".png");
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("first step", PickleStepStatus.Failed, "boom",
                        new[] { new PickleAttachment("shot", "image/png", missing) }),
                    new("second step", PickleStepStatus.Skipped, null),
                }
            };

            string formatted = null;
            Assert.DoesNotThrow(() => formatted = CucumberMessagesReportWriter.Format(new[] { result }));

            var parsed = ParseAllLines(formatted); // every line, including the placeholder, must still parse
            Assert.AreEqual(2, parsed.Count(d => d.ContainsKey("testStepFinished")));
            CollectionAssert.Contains(parsed[^1].Keys, "testRunFinished");
            Assert.IsTrue(parsed.Any(d => d.ContainsKey("testCaseFinished")));

            var placeholder = FirstEnvelopeNamed(parsed, "attachment");
            Assert.AreEqual("IDENTITY", placeholder["contentEncoding"]);
            Assert.AreEqual("text/plain", placeholder["mediaType"]);
            StringAssert.Contains("could not be read", (string)placeholder["body"]);
        }
    }
}
