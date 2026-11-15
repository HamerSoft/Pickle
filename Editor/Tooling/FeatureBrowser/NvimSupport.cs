using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Checks whether Neovim is reachable on <c>PATH</c> and builds the per-OS shell command
    /// to launch it in a new terminal window. All real file-system and OS access is confined to
    /// <see cref="IsAvailable"/>; everything else is pure, injected logic so it is unit-testable
    /// without a real <c>nvim</c> installation or an actual terminal.
    /// </summary>
    internal static class NvimSupport
    {
        internal enum RuntimeOs
        {
            Windows,
            MacOS,
            Linux
        }

        private static readonly string[] WindowsExecutableSuffixes = { ".exe", ".cmd", ".bat" };

        /// <summary>
        /// Whether an executable named <paramref name="executableBaseName"/> exists in any of
        /// <paramref name="pathDirectories"/>, per <paramref name="fileExists"/>. On Windows, any
        /// of the <c>.exe</c>/<c>.cmd</c>/<c>.bat</c> suffixes counts as a match.
        /// </summary>
        internal static bool IsOnPath(IEnumerable<string> pathDirectories, Func<string, bool> fileExists,
            string executableBaseName, bool isWindows)
        {
            var candidateNames = isWindows
                ? WindowsExecutableSuffixes.Select(suffix => executableBaseName + suffix)
                : new[] { executableBaseName };

            return pathDirectories.Any(dir => candidateNames.Any(name => SafeFileExists(fileExists, dir, name)));
        }

        /// <summary>
        /// Combines <paramref name="dir"/> and <paramref name="name"/> and checks <paramref name="fileExists"/>,
        /// treating a malformed PATH entry (e.g. one containing an invalid path character, which
        /// <see cref="Path.Combine(string, string)"/> would throw on) as simply not matching, rather than
        /// letting the exception propagate out of <see cref="IsOnPath"/> and break the caller (e.g. <c>CreateGUI</c>).
        /// </summary>
        private static bool SafeFileExists(Func<string, bool> fileExists, string dir, string name)
        {
            try
            {
                return fileExists(Path.Combine(dir, name));
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Real-world check: whether <c>nvim</c> is on the current process's <c>PATH</c>.
        /// </summary>
        internal static bool IsAvailable() => IsOnPath(
            Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ?? Array.Empty<string>(),
            File.Exists, "nvim", Application.platform == RuntimePlatform.WindowsEditor);

        /// <summary>
        /// Shell command to open <paramref name="featureFilePath"/> in <c>nvim</c> via a new
        /// <c>cmd.exe</c> window on Windows.
        /// </summary>
        internal static (string fileName, string arguments) BuildWindowsLaunchCommand(string featureFilePath)
        {
            return ("cmd.exe", $"/c start \"\" nvim \"{featureFilePath}\"");
        }

        /// <summary>
        /// Shell command to open <paramref name="featureFilePath"/> in <c>nvim</c> via a new
        /// Terminal.app window on macOS, driven through <c>osascript</c>.
        /// </summary>
        internal static (string fileName, string arguments) BuildMacLaunchCommand(string featureFilePath)
        {
            return ("osascript", $"-e 'tell application \"Terminal\" to do script \"nvim \\\"{featureFilePath}\\\"\"'");
        }

        /// <summary>
        /// Linux terminal emulators to try, in preference order, each paired with the argument
        /// template (<c>{0}</c> is the feature file path) used to make it run <c>nvim</c>.
        /// </summary>
        internal static readonly (string Binary, string ArgsTemplate)[] LinuxTerminalCandidates =
        {
            ("x-terminal-emulator", "-e nvim \"{0}\""),
            ("gnome-terminal", "-- nvim \"{0}\""),
            ("konsole", "-e nvim \"{0}\""),
            ("xterm", "-e nvim \"{0}\""),
        };

        /// <summary>
        /// Shell command to open <paramref name="featureFilePath"/> in <c>nvim</c> using the
        /// first available terminal in <see cref="LinuxTerminalCandidates"/>, per
        /// <paramref name="binaryExists"/>. Returns <c>(null, null)</c> when none are available.
        /// </summary>
        internal static (string fileName, string arguments) BuildLinuxLaunchCommand(Func<string, bool> binaryExists,
            string featureFilePath)
        {
            foreach (var (binary, argsTemplate) in LinuxTerminalCandidates)
            {
                if (binaryExists(binary))
                {
                    return (binary, string.Format(argsTemplate, featureFilePath));
                }
            }

            return (null, null);
        }
    }
}
