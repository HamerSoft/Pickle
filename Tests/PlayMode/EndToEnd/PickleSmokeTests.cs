using HamerSoft.Pickle.Editor.Execution;

namespace HamerSoft.Pickle.Tests.PlayMode.EndToEnd
{
    /// <summary>
    /// Concrete <see cref="GherkinSuiteAttribute"/> marker for the PlayMode test assembly. Unlike
    /// Tests/Editor (which uses an abstract marker so Task 1's unrelated Fixtures/*.feature files
    /// don't get fanned out as real tests), Tests/PlayMode has no other .feature files, so a concrete
    /// marker here is safe: it lets NUnit's IFixtureBuilder pipeline discover and run
    /// GoldPickup.feature for real during a normal PlayMode test run.
    /// </summary>
    [GherkinSuite]
    public class PickleSmokeTests
    {
    }
}
