using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.Compilation;
using Assembly = System.Reflection.Assembly;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>Whether a Pickle test assembly runs under Unity's EditMode or PlayMode test runner.</summary>
    public enum PickleTestMode
    {
        EditMode,
        PlayMode
    }

    /// <summary>
    /// Derives a test assembly's run mode (EditMode vs PlayMode) from its Editor-only platform
    /// restriction, and finds the <c>.feature</c> files that live under that assembly's folder.
    /// </summary>
    public static class FeatureFileLocator
    {
        /// <summary>
        /// Looks up <paramref name="assembly"/> among the assemblies known to
        /// <see cref="CompilationPipeline"/> and returns <see cref="PickleTestMode.EditMode"/> if it is
        /// restricted to the Editor platform, otherwise <see cref="PickleTestMode.PlayMode"/>.
        /// </summary>
        public static PickleTestMode ModeForAssembly(Assembly assembly)
        {
            var name = assembly.GetName().Name;
            var compiledAssembly = CompilationPipeline.GetAssemblies()
                .FirstOrDefault(a => a.name == name);

            var isEditorOnly = compiledAssembly != null
                               && (compiledAssembly.flags & AssemblyFlags.EditorAssembly) != 0;

            return isEditorOnly ? PickleTestMode.EditMode : PickleTestMode.PlayMode;
        }

        /// <summary>
        /// Finds every <c>.feature</c> file under the folder that contains
        /// <paramref name="assembly"/>'s <c>.asmdef</c>, searching recursively but not into a sub-folder that
        /// belongs to another assembly (see <see cref="FindFeatureFilesUnder"/>). Sorted by path (ordinal), so test
        /// order and duplicate-name disambiguation are the same on every machine.
        /// </summary>
        public static IReadOnlyList<string> FindFeatureFiles(Assembly assembly)
        {
            var folder = AssemblyFolder(assembly);
            if (folder == null || !Directory.Exists(folder))
            {
                return Array.Empty<string>();
            }

            return FindFeatureFilesUnder(folder);
        }

        /// <summary>
        /// Finds every <c>.feature</c> file under <paramref name="rootFolder"/>, recursively, sorted by full path
        /// (ordinal). Recursion stops at any sub-folder holding its own <c>.asmdef</c> or <c>.asmref</c>: that folder's
        /// files belong to a different assembly, and would otherwise be built twice - once under each marker.
        /// </summary>
        public static IReadOnlyList<string> FindFeatureFilesUnder(string rootFolder)
        {
            var found = new List<string>();
            Collect(rootFolder, found);
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        private static void Collect(string folder, List<string> found)
        {
            const string searchPattern = "*.feature";
            found.AddRange(Directory.GetFiles(folder, searchPattern, SearchOption.TopDirectoryOnly));
            foreach (var child in Directory.GetDirectories(folder))
            {
                if (IsAssemblyRoot(child))
                {
                    continue;
                }

                Collect(child, found);
            }
        }

        private static bool IsAssemblyRoot(string folder)
        {
            const string searchPattern = "*.asmdef";
            return Directory.EnumerateFiles(folder, searchPattern, SearchOption.TopDirectoryOnly).Any()
                   || Directory.EnumerateFiles(folder, searchPattern, SearchOption.TopDirectoryOnly).Any();
        }

        private static string AssemblyFolder(Assembly assembly)
        {
            var name = assembly.GetName().Name;
            var asmdefPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(name);
            if (string.IsNullOrEmpty(asmdefPath))
            {
                return null;
            }

            return Path.GetFullPath(Path.GetDirectoryName(asmdefPath) ?? string.Empty);
        }
    }
}