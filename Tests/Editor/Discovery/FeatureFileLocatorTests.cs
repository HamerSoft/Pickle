using System;
using System.IO;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;
using UnityEditor.Compilation;
using Assembly = System.Reflection.Assembly;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class FeatureFileLocatorTests
    {
        [Test]
        public void ModeForAssembly_ReturnsEditMode_ForEditorOnlyAssembly()
        {
            // this test assembly itself is Editor-only
            var mode = FeatureFileLocator.ModeForAssembly(typeof(FeatureFileLocatorTests).Assembly);
            Assert.AreEqual(PickleTestMode.EditMode, mode);
        }

        [Test]
        public void FindFeatureFiles_ReturnsFeatureFilesUnderTheAssemblyFolder()
        {
            var tempFeaturePath = CreateTempFeatureFileUnder(typeof(FeatureFileLocatorTests).Assembly);
            try
            {
                var found = FeatureFileLocator.FindFeatureFiles(typeof(FeatureFileLocatorTests).Assembly);
                // Assert.Contains requires a non-generic ICollection, which IReadOnlyList<string> (the
                // specified return type) does not implicitly convert to; CollectionAssert.Contains takes
                // IEnumerable instead, so it accepts IReadOnlyList<string> directly.
                CollectionAssert.Contains(found, tempFeaturePath);
            }
            finally
            {
                DeleteTempFeatureFile(tempFeaturePath);
            }
        }

        private static string CreateTempFeatureFileUnder(Assembly assembly)
        {
            var folder = AssemblyFolderFor(assembly);
            var path = Path.Combine(folder, $"__pickle_temp_{Guid.NewGuid():N}.feature");
            File.WriteAllText(path, "Feature: Temp\n  Scenario: Temp\n    Given nothing\n");
            return path;
        }

        private static void DeleteTempFeatureFile(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private static string AssemblyFolderFor(Assembly assembly)
        {
            var asmdefPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.GetName().Name);
            return Path.GetFullPath(Path.GetDirectoryName(asmdefPath));
        }
    }
}
