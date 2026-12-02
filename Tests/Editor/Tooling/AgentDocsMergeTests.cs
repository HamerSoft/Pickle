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
            Assert.AreEqual($"{existing}\n{AgentDocsMerge.BeginMarker}\nHello.\n{AgentDocsMerge.EndMarker}\n", result.Content);
        }

        [Test]
        public void Merge_OneExistingBlock_ReplacesItInPlace_PreservesSurroundingContent()
        {
            var existing = $"# Before\n\n{AgentDocsMerge.BeginMarker}\nOld body.\n{AgentDocsMerge.EndMarker}\n\n# After\n";
            var result = AgentDocsMerge.Merge(existing, "New body.");

            Assert.AreEqual(AgentDocsMergeStatus.Updated, result.Status);
            Assert.AreEqual($"# Before\n\n{AgentDocsMerge.BeginMarker}\nNew body.\n{AgentDocsMerge.EndMarker}\n\n# After\n", result.Content);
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
        public void Merge_OrphanBeginMarkerWithNoEndMarker_IsAmbiguous_LeavesContentUnchanged()
        {
            // A lone BEGIN with no END must never be treated as "no block present" - appending a
            // fresh block after it would make the *next* run's lazy BEGIN..END match span from this
            // orphan BEGIN through the new block's END, silently deleting everything between them
            // (including any of the user's own unrelated content).
            var existing = $"# Proj\n\n{AgentDocsMerge.BeginMarker}\norphan, no matching end\n";
            var result = AgentDocsMerge.Merge(existing, "New body.");

            Assert.AreEqual(AgentDocsMergeStatus.Ambiguous, result.Status);
            Assert.AreEqual(existing, result.Content);
        }

        [Test]
        public void Merge_OrphanEndMarkerWithNoBeginMarker_IsAmbiguous_LeavesContentUnchanged()
        {
            var existing = $"# Proj\n\norphan, no matching begin\n{AgentDocsMerge.EndMarker}\n";
            var result = AgentDocsMerge.Merge(existing, "New body.");

            Assert.AreEqual(AgentDocsMergeStatus.Ambiguous, result.Status);
            Assert.AreEqual(existing, result.Content);
        }

        [Test]
        public void Merge_EndMarkerBeforeBeginMarker_IsAmbiguous_LeavesContentUnchanged()
        {
            var existing = $"{AgentDocsMerge.EndMarker}\n...\n{AgentDocsMerge.BeginMarker}\n";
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
