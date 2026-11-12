using System;
using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class FeatureFileChangeWatcherTests
    {
        [Test]
        public void AnyFeatureFileTouched_AllEmpty_ReturnsFalse()
        {
            Assert.IsFalse(FeatureFileChangeWatcher.AnyFeatureFileTouched(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()));
        }

        [TestCase(new[] { "Assets/A.cs" }, new string[0], new string[0], new string[0], false)]
        [TestCase(new[] { "Assets/A.feature" }, new string[0], new string[0], new string[0], true)]
        [TestCase(new string[0], new[] { "Assets/A.feature" }, new string[0], new string[0], true)]
        [TestCase(new string[0], new string[0], new[] { "Assets/A.feature" }, new string[0], true)]
        [TestCase(new string[0], new string[0], new string[0], new[] { "Assets/A.feature" }, true)]
        public void AnyFeatureFileTouched_DetectsFeatureFileInAnyArray(string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool expected)
        {
            Assert.AreEqual(expected, FeatureFileChangeWatcher.AnyFeatureFileTouched(imported, deleted, moved, movedFrom));
        }
    }
}
