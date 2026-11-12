using HamerSoft.Pickle.Editor.Tooling.FeatureBrowser;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling.FeatureBrowser
{
    public class NvimSupportTests
    {
        [Test]
        public void IsOnPath_FindsExecutable_InAnyOfTheGivenDirectories()
        {
            bool Exists(string p) => p == "/usr/local/bin/nvim";
            Assert.IsTrue(NvimSupport.IsOnPath(new[] { "/usr/bin", "/usr/local/bin" }, Exists, "nvim", isWindows: false));
        }

        [Test]
        public void IsOnPath_ReturnsFalse_WhenNotFoundAnywhere()
        {
            Assert.IsFalse(NvimSupport.IsOnPath(new[] { "/usr/bin" }, _ => false, "nvim", isWindows: false));
        }

        [TestCase("/dir/nvim.exe")]
        [TestCase("/dir/nvim.cmd")]
        [TestCase("/dir/nvim.bat")]
        public void IsOnPath_Windows_AcceptsAnyKnownExecutableSuffix(string matchingPath)
        {
            Assert.IsTrue(NvimSupport.IsOnPath(new[] { "/dir" }, p => p == matchingPath, "nvim", isWindows: true));
        }

        [Test]
        public void BuildWindowsLaunchCommand_UsesCmdStart()
        {
            var (fileName, arguments) = NvimSupport.BuildWindowsLaunchCommand("C:\\proj\\a.feature");
            Assert.AreEqual("cmd.exe", fileName);
            Assert.AreEqual("/c start \"\" nvim \"C:\\proj\\a.feature\"", arguments);
        }

        [Test]
        public void BuildMacLaunchCommand_UsesOsascriptTerminal()
        {
            var (fileName, arguments) = NvimSupport.BuildMacLaunchCommand("/proj/a.feature");
            Assert.AreEqual("osascript", fileName);
            Assert.AreEqual("-e 'tell application \"Terminal\" to do script \"nvim \\\"/proj/a.feature\\\"\"'", arguments);
        }

        [Test]
        public void BuildLinuxLaunchCommand_PicksFirstAvailableCandidate_InDeclaredOrder()
        {
            var (fileName, arguments) = NvimSupport.BuildLinuxLaunchCommand(bin => bin == "konsole", "/proj/a.feature");
            Assert.AreEqual("konsole", fileName);
            Assert.AreEqual("-e nvim \"/proj/a.feature\"", arguments);
        }

        [Test]
        public void BuildLinuxLaunchCommand_ReturnsNulls_WhenNoCandidateIsAvailable()
        {
            var (fileName, arguments) = NvimSupport.BuildLinuxLaunchCommand(_ => false, "/proj/a.feature");
            Assert.IsNull(fileName);
            Assert.IsNull(arguments);
        }
    }
}
