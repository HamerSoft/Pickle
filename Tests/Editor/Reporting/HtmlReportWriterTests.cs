using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class HtmlReportWriterTests
    {
        [Test]
        public void Format_ListsFeatureScenarioAndEachStepsStatus()
        {
            var result = new PickleScenarioResult
            {
                FeatureName = "Inventory pickup",
                ScenarioTestName = "Player picks up a gold coin",
                Steps = new List<PickleStepResult>
                {
                    new("the player is standing next to a gold coin", PickleStepStatus.Passed, null),
                    new("the player interacts with the coin", PickleStepStatus.Undefined, "no step definition found"),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("Inventory pickup", html);
            StringAssert.Contains("Player picks up a gold coin", html);
            StringAssert.Contains("no step definition found", html);
            StringAssert.Contains("Undefined", html);
        }

        [Test]
        public void Format_AStepWithAnAttachment_EmbedsItAsBase64()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "html-writer-test.png");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null,
                        new[] { new PickleAttachment("shot", "image/png", path) }),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("data:image/png;base64,", html);
        }

        [Test]
        public void Format_AnUnnamedNonImageAttachment_RendersADownloadLink_NamedAfterItsFile()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "html-writer-unnamed.txt");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null,
                        new[] { new PickleAttachment(null, "text/plain", path) }),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("download=\"html-writer-unnamed.txt\"", html);
            StringAssert.Contains(">html-writer-unnamed.txt</a>", html);
            StringAssert.Contains("href=\"data:text/plain;base64,", html);
            StringAssert.DoesNotContain("<img", html, "a non-image attachment must take the download-link branch");
        }

        [Test]
        public void Format_AnAttachmentWhoseFileIsMissing_DoesNotThrow_AndStillRendersTheRestOfTheScenario()
        {
            var missing = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "html-writer-missing-" + System.Guid.NewGuid() + ".png");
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

            string html = null;
            Assert.DoesNotThrow(() => html = HtmlReportWriter.Format(new[] { result }));

            StringAssert.Contains("second step", html);
            StringAssert.Contains("could not be read", html);
            StringAssert.EndsWith("</body></html>", html.TrimEnd());
        }

        [Test]
        public void Format_AMediaTypeContainingAQuote_IsHtmlEncodedInsideTheDataUriAttribute()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "html-writer-quote.png");
            System.IO.File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var result = new PickleScenarioResult
            {
                FeatureName = "F",
                ScenarioTestName = "S",
                Steps = new List<PickleStepResult>
                {
                    new("a step", PickleStepStatus.Passed, null,
                        new[] { new PickleAttachment("shot", "image/png\"onerror=alert(1)", path) }),
                }
            };

            var html = HtmlReportWriter.Format(new[] { result });

            StringAssert.Contains("src=\"data:image/png&quot;onerror=alert(1);base64,", html);
            StringAssert.DoesNotContain("\"onerror", html, "the raw quote must not break out of the attribute");
        }

        [Test]
        public void Format_AScenarioWithNoStepsAndNoAttachments_StillProducesValidOutput()
        {
            var result = new PickleScenarioResult { FeatureName = "F", ScenarioTestName = "S", Steps = new List<PickleStepResult>() };
            Assert.DoesNotThrow(() => HtmlReportWriter.Format(new[] { result }));
        }
    }
}
