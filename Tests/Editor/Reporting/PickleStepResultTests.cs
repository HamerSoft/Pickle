using HamerSoft.Pickle.Editor.Reporting;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Reporting
{
    public class PickleStepResultTests
    {
        [TestCase(PickleStepStatus.Passed, true)]
        [TestCase(PickleStepStatus.Failed, false)]
        [TestCase(PickleStepStatus.Skipped, false)]
        [TestCase(PickleStepStatus.Undefined, false)]
        public void Passed_IsDerivedFromStatus(PickleStepStatus status, bool expectedPassed)
        {
            var result = new PickleStepResult("a step", status, null);
            Assert.AreEqual(status, result.Status);
            Assert.AreEqual(expectedPassed, result.Passed);
        }
    }
}
