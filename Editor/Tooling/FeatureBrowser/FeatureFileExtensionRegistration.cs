using System;
using System.Linq;
using UnityEditor;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Ensures ".feature" is registered in Project Settings -> Editor -> "Additional extensions to
    /// include" (<see cref="EditorSettings.projectGenerationUserExtensions"/>). Most code editor
    /// integrations (VS Code/Rider/Visual Studio) refuse to open a file whose extension isn't in that
    /// list, which otherwise makes the Feature File Browser's "Edit" button silently fall back to the
    /// OS default application instead of the editor configured under Preferences -> External Tools
    /// (see <c>FeatureFileBrowserWindow.OnEditButtonClicked</c>). All real <see cref="EditorSettings"/>
    /// access is confined to <see cref="EnsureRegistered"/>; the actual list update is pure and
    /// unit-testable without touching real Editor state.
    /// </summary>
    internal static class FeatureFileExtensionRegistration
    {
        internal const string Extension = "feature";

        /// <summary>Adds <see cref="Extension"/> to <paramref name="current"/> if it isn't already there, else returns <paramref name="current"/> unchanged.</summary>
        internal static string[] WithExtensionRegistered(string[] current)
        {
            if (current.Contains(Extension))
            {
                return current;
            }

            var updated = new string[current.Length + 1];
            Array.Copy(current, updated, current.Length);
            updated[current.Length] = Extension;
            return updated;
        }

        [InitializeOnLoadMethod]
        private static void EnsureRegistered()
        {
            var current = EditorSettings.projectGenerationUserExtensions;
            var updated = WithExtensionRegistered(current);
            if (updated != current)
            {
                EditorSettings.projectGenerationUserExtensions = updated;
            }
        }
    }
}
