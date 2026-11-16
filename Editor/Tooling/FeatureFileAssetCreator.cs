using System.IO;
using UnityEditor;
using UnityEditor.ProjectWindowCallback;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// Adds "Feature File" to the Project window's right-click Create menu, so a new <c>.feature</c>
    /// file can be scaffolded the same way Unity scaffolds a new C# script: the Project window drops
    /// into inline rename mode first, and the typed name becomes both the file name and the
    /// <c>Feature:</c> title inside it.
    /// </summary>
    public static class FeatureFileAssetCreator
    {
        internal const string DefaultFileName = "New Feature File.feature";

        [MenuItem("Assets/Create/Pickle/Feature File", priority = 83)]
        private static void CreateFeatureFile()
        {
            var icon = EditorGUIUtility.FindTexture("DefaultAsset Icon");
            var action = ScriptableObject.CreateInstance<CreateFeatureFileAction>();
            var targetPath = Path.Combine(GetTargetFolder(), DefaultFileName).Replace('\\', '/');
#if UNITY_7000_0_OR_NEWER
            ProjectWindowUtil.StartNameEditingIfProjectWindowExists(default(EntityId), action, targetPath, icon, null);
#else
            ProjectWindowUtil.StartNameEditingIfProjectWindowExists(0, action, targetPath, icon, null);
#endif
        }

        /// <summary>
        /// Mirrors Unity's own "Assets/Create" folder resolution: the selected folder, or the folder
        /// containing the selected asset, or "Assets" when nothing useful is selected.
        /// </summary>
        private static string GetTargetFolder()
        {
            var selected = Selection.activeObject;
            if (selected == null)
                return "Assets";

            var path = AssetDatabase.GetAssetPath(selected);
            if (string.IsNullOrEmpty(path))
                return "Assets";

            return AssetDatabase.IsValidFolder(path) ? path : Path.GetDirectoryName(path)?.Replace('\\', '/');
        }

        /// <summary>Gherkin skeleton for a new feature file, titled after the name the user typed.</summary>
        internal static string BuildContent(string featureName)
        {
            return $"Feature: {featureName}\n\n  Scenario: \n    Given \n";
        }

        private static void CreateAsset(string pathName)
        {
            var featureName = Path.GetFileNameWithoutExtension(pathName);
            File.WriteAllText(pathName, BuildContent(featureName));
            AssetDatabase.ImportAsset(pathName);
            ProjectWindowUtil.ShowCreatedAsset(AssetDatabase.LoadAssetAtPath<Object>(pathName));
        }

#if UNITY_7000_0_OR_NEWER
        // EndNameEditAction/int instanceId are error-level obsolete under Unity 7; this is their replacement.
        private class CreateFeatureFileAction : AssetCreationEndAction
        {
            public override void Action(EntityId entityId, string pathName, string resourceFile) => CreateAsset(pathName);
        }
#else
        private class CreateFeatureFileAction : EndNameEditAction
        {
            public override void Action(int instanceId, string pathName, string resourceFile) => CreateAsset(pathName);
        }
#endif
    }
}
