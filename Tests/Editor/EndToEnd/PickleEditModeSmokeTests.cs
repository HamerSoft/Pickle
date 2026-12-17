using HamerSoft.Pickle.Editor.Execution;

namespace HamerSoft.Pickle.Tests.Editor.EndToEnd
{
    /// <summary>
    /// Concrete <see cref="GherkinSuiteAttribute"/> marker for the EditMode end-to-end test assembly.
    /// Lives in its own nested assembly so the Editor fixture .feature files (including the deliberately
    /// malformed one under Tests/Editor/Fixtures) are not picked up by this marker, while this assembly's
    /// own logic-only .feature files are discovered and run as real EditMode tests.
    /// </summary>
    [GherkinSuite]
    public class PickleEditModeSmokeTests
    {
    }
}
