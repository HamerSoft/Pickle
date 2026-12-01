using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class AgentDocsMergeTests
    {
        [Test]
        public void Merge_NoExistingContent_ProducesJustTheWrappedBlock()
        {
            var result = AgentDocsMerge.Merge(null, "Hello.");

            Assert.AreEqual(AgentDocsMergeStatus.Created, result.Status);
            Assert.AreEqual($"{AgentDocsMerge.BeginMarker}\nHello.\n{AgentDocsMerge.EndMarker}\n", result.Content);
        }

        [Test]
        public void Merge_NoExistingBlock_AppendsBlockAfterUnrelatedContent()
        {
            var existing = "# My Project\n\nSome notes.\n";
            var result = AgentDocsMerge.Merge(existing, "Hello.");

            Assert.AreEqual(AgentDocsMergeStatus.Created, result.Status);
            StringAssert.StartsWith(existing, result.Content);
            StringAssert.Contains(AgentDocsMerge.BeginMarker, result.Content);
        }

        [Test]
        public void Merge_OneExistingBlock_ReplacesItInPlace_PreservesSurroundingContent()
        {
            var existing = $"# Before\n\n{AgentDocsMerge.BeginMarker}\nOld body.\n{AgentDocsMerge.EndMarker}\n\n# After\n";
            var result = AgentDocsMerge.Merge(existing, "New body.");

            Assert.AreEqual(AgentDocsMergeStatus.Updated, result.Status);
            StringAssert.Contains("# Before", result.Content);
            StringAssert.Contains("# After", result.Content);
            StringAssert.Contains("New body.", result.Content);
            StringAssert.DoesNotContain("Old body.", result.Content);
        }

        [Test]
        public void Merge_TwoExistingBlocks_IsAmbiguous_LeavesContentUnchanged()
        {
            var existing = $"{AgentDocsMerge.BeginMarker}\nA\n{AgentDocsMerge.EndMarker}\n{AgentDocsMerge.BeginMarker}\nB\n{AgentDocsMerge.EndMarker}\n";
            var result = AgentDocsMerge.Merge(existing, "New body.");

            Assert.AreEqual(AgentDocsMergeStatus.Ambiguous, result.Status);
            Assert.AreEqual(existing, result.Content);
        }

        [Test]
        public void Merge_RunningTwice_IsIdempotent()
        {
            var once = AgentDocsMerge.Merge(null, "Hello.");
            var twice = AgentDocsMerge.Merge(once.Content, "Hello.");

            Assert.AreEqual(AgentDocsMergeStatus.Updated, twice.Status);
            Assert.AreEqual(once.Content, twice.Content);
        }
    }
}
