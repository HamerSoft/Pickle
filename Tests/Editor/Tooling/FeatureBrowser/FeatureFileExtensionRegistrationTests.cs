using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;
using UnityEditor;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureFileExtensionRegistrationTests
    {
        [Test]
        public void WithExtensionRegistered_AddsFeature_WhenNotPresent()
        {
            var updated = FeatureFileExtensionRegistration.WithExtensionRegistered(new[] { "txt", "xml" });

            CollectionAssert.AreEquivalent(new[] { "txt", "xml", "feature" }, updated);
        }

        [Test]
        public void WithExtensionRegistered_ReturnsTheSameArray_WhenAlreadyPresent()
        {
            var current = new[] { "txt", "feature", "xml" };

            var updated = FeatureFileExtensionRegistration.WithExtensionRegistered(current);

            Assert.AreSame(current, updated);
        }

        [Test]
        public void EnsureRegistered_AddsFeatureToProjectGenerationUserExtensions_WhenMissing()
        {
            var original = EditorSettings.projectGenerationUserExtensions;
            try
            {
                EditorSettings.projectGenerationUserExtensions = original.Where(e => e != "feature").ToArray();

                var method = typeof(FeatureFileExtensionRegistration).GetMethod("EnsureRegistered",
                    BindingFlags.NonPublic | BindingFlags.Static);
                method.Invoke(null, null);

                CollectionAssert.Contains(EditorSettings.projectGenerationUserExtensions, "feature");
            }
            finally
            {
                EditorSettings.projectGenerationUserExtensions = original;
            }
        }
    }
}
