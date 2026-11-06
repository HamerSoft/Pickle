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
        /// <paramref name="assembly"/>'s <c>.asmdef</c>, searching recursively.
        /// </summary>
        public static IReadOnlyList<string> FindFeatureFiles(Assembly assembly)
        {
            var folder = AssemblyFolder(assembly);
            if (folder == null || !Directory.Exists(folder))
            {
                return Array.Empty<string>();
            }

            return Directory.GetFiles(folder, "*.feature", SearchOption.AllDirectories);
        }

        private static string AssemblyFolder(Assembly assembly)
        {
            var name = assembly.GetName().Name;
            var asmdefPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(name);
            if (string.IsNullOrEmpty(asmdefPath))
            {
                return null;
            }

            return Path.GetFullPath(Path.GetDirectoryName(asmdefPath));
        }
    }
}
