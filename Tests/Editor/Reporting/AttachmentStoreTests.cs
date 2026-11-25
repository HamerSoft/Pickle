using System.IO;
using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;
using UnityEngine;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class AttachmentStoreTests
    {
        [Test]
        public void Save_WritesTheExactBytes_UnderTheScenarioFolder_WithTheMediaTypesExtension()
        {
            var data = new byte[] { 1, 2, 3 };
            var attachment = AttachmentStore.Save("My Scenario", "step", 0, data, "image/png", "shot");

            StringAssert.Contains(Path.Combine("pickle-attachments", "My_Scenario"), attachment.Path);
            StringAssert.EndsWith(".png", attachment.Path);
            Assert.AreEqual("image/png", attachment.MediaType);
            Assert.AreEqual("shot", attachment.Name);
            CollectionAssert.AreEqual(data, File.ReadAllBytes(attachment.Path));
        }

        [Test]
        public void Save_SanitizesInvalidFileNameCharacters_InScenarioAndName()
        {
            var attachment = AttachmentStore.Save("Scenario: with / bad * chars", "scenario", 0,
                new byte[] { 1 }, "text/plain", "a/b:c");

            var scenarioFolder = Path.GetFileName(Path.GetDirectoryName(attachment.Path));
            var fileName = Path.GetFileName(attachment.Path);
            foreach (var invalid in new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' })
            {
                Assert.IsFalse(scenarioFolder.Contains(invalid), $"scenario folder contains '{invalid}'");
                Assert.IsFalse(fileName.Contains(invalid), $"file name contains '{invalid}'");
            }
            Assert.DoesNotThrow(() => File.ReadAllBytes(attachment.Path));
        }

        [Test]
        public void Save_UnknownMediaType_FallsBackToABinExtension()
        {
            var attachment = AttachmentStore.Save("S", "step", 0, new byte[] { 1 }, "application/x-unknown", null);
            StringAssert.EndsWith(".bin", attachment.Path);
        }

        [Test]
        public void Save_StepAndScenarioScopesForTheSameIndex_NeverCollide()
        {
            var step = AttachmentStore.Save("S", "step", 0, new byte[] { 1 }, "image/png", null);
            var scenario = AttachmentStore.Save("S", "scenario", 0, new byte[] { 2 }, "image/png", null);

            Assert.AreNotEqual(step.Path, scenario.Path);
            Assert.AreEqual(1, File.ReadAllBytes(step.Path)[0]);
            Assert.AreEqual(2, File.ReadAllBytes(scenario.Path)[0]);
        }

        [Test]
        public void SaveFromFile_ReadsTheFile_AndInfersMediaTypeFromItsExtension()
        {
            var sourcePath = Path.Combine(Application.temporaryCachePath, "attachment-store-test-source.png");
            File.WriteAllBytes(sourcePath, new byte[] { 9, 9, 9 });

            var attachment = AttachmentStore.SaveFromFile("S", "step", 0, sourcePath, null);

            Assert.AreEqual("image/png", attachment.MediaType);
            CollectionAssert.AreEqual(new byte[] { 9, 9, 9 }, File.ReadAllBytes(attachment.Path));
        }
    }
}
