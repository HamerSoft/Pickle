using System.Reflection;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Pipeline;
using NUnit.Framework;
using Unity.Pipeline.Commands;

namespace HamerSoft.Pickle.Tests.Editor.Pipeline
{
    public class PickleDryRunCommandTests
    {
        [Test]
        public void Run_ReturnsFormattedReportFromRunAll()
        {
            var expected = PickleDryRunReportFormatter.FormatReport(PickleDryRun.RunAll());
            Assert.AreEqual(expected, PickleDryRunCommand.Run());
        }

        [Test]
        public void Run_IsRegisteredAsPickleDryRunCliCommand()
        {
            var method = typeof(PickleDryRunCommand).GetMethod(nameof(PickleDryRunCommand.Run));
            var attr = method.GetCustomAttribute<CliCommandAttribute>();
            Assert.IsNotNull(attr);
            Assert.AreEqual("pickle_dry_run", attr.Name);
        }
    }
}
