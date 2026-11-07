using System.Collections;
using HamerSoft.Pickle.Editor.Execution;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace HamerSoft.Pickle.Samples.SphereDemo
{
    /// <summary>
    /// Fans <c>SphereDemo.feature</c> out into real PlayMode tests. <see cref="SetUp"/> reloads the demo
    /// scene fresh before every scenario (via Unity's own <see cref="UnitySetUpAttribute"/> and
    /// <see cref="EditorSceneManager.LoadSceneInPlayMode"/>, the Editor API meant for loading a scene in a
    /// PlayMode test without adding it to Build Settings), so "the scene is empty" is true by construction
    /// for the first scenario, with no hand-written teardown.
    /// </summary>
    [GherkinSuite]
    public class SphereDemoGherkinSuite
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return EditorSceneManager.LoadSceneInPlayMode(FindScenePath(),
                new LoadSceneParameters(LoadSceneMode.Single));
        }

        /// <summary>
        /// Locates the demo scene by name rather than a hardcoded path: this package ships it under
        /// <c>Samples~</c>, which Package Manager copies to a different path (under the importing
        /// project's own <c>Assets/Samples/...</c>) depending on where the user imports it.
        /// </summary>
        static string FindScenePath()
        {
            var guids = AssetDatabase.FindAssets("SphereDemo t:Scene");
            if (guids.Length == 0)
            {
                throw new System.Exception("Pickle SphereDemo sample: could not find SphereDemo.unity in the project.");
            }

            return AssetDatabase.GUIDToAssetPath(guids[0]);
        }
    }
}
