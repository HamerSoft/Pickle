using System.IO;
using System.Linq;
using System.Text;
using HamerSoft.Pickle.Editor.Execution;
using UnityEditor;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Tooling
{
    /// <summary>
    /// One-time setup convenience: select a test assembly's folder in the Project window and run
    /// <c>Tools/HamerSoft/Pickle/Add Gherkin Suite Marker</c> to scaffold the single, concrete
    /// <see cref="GherkinSuiteAttribute"/>-marked class that assembly needs so NUnit's <c>IFixtureBuilder</c>
    /// pipeline fans its <c>.feature</c> files out into real tests (see <see cref="GherkinSuiteAttribute"/>).
    /// </summary>
    public static class GherkinSuiteScaffolder
    {
        const string MENU_PATH = "Tools/HamerSoft/Pickle/Add Gherkin Suite Marker";

        /// <summary>Known root namespace for this package's own scripts; see Editor/Tooling -&gt; HamerSoft.Pickle.Editor.Tooling.</summary>
        private const string PackageAssemblyPrefix = "com.hamersoft.pickle";

        private const string PackageRootNamespace = "HamerSoft.Pickle";

        [MenuItem(MENU_PATH)]
        private static void AddMarker()
        {
            var folderPath = GetSelectedFolderPath();
            if (folderPath == null)
            {
                Debug.LogError($"Pickle: select a folder in the Project window before running '{MENU_PATH}'.");
                return;
            }

            var className = DeriveClassName(folderPath);
            var namespaceName = DeriveNamespace(folderPath);
            var filePath = Path.Combine(folderPath, className + ".cs");

            if (File.Exists(filePath))
            {
                Debug.LogWarning($"Pickle: '{filePath}' already exists; not overwriting.");
                return;
            }

            File.WriteAllText(filePath, BuildFileContents(namespaceName, className));
            AssetDatabase.ImportAsset(filePath);
            Debug.Log($"Pickle: created '{filePath}'.");
        }

        [MenuItem(MENU_PATH, true)]
        private static bool CanAddMarker()
        {
            return GetSelectedFolderPath() != null;
        }

        private static string GetSelectedFolderPath()
        {
            var active = Selection.activeObject;
            if (active == null)
                return null;

            var path = AssetDatabase.GetAssetPath(active);
            return !string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path) ? path : null;
        }

        static string BuildFileContents(string namespaceName, string className)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"using {typeof(GherkinSuiteAttribute).Namespace};");
            sb.AppendLine();
            sb.AppendLine($"namespace {namespaceName}");
            sb.AppendLine("{");
            sb.AppendLine($"    [GherkinSuite] public class {className} {{ }}");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string DeriveClassName(string folderPath)
        {
            var folderName = Path.GetFileName(folderPath.TrimEnd('/'));
            return SanitizeIdentifier(folderName) + "GherkinSuite";
        }

        /// <summary>
        /// Mirrors Pickle's own folder-to-namespace convention (e.g. Editor/Execution -&gt;
        /// HamerSoft.Pickle.Editor.Execution): walk up from the selected folder to the nearest .asmdef, turn
        /// that assembly's name into a root namespace, then append any subfolder path below it. Falls back to
        /// the folder's own name when no .asmdef can be found (e.g. the folder sits directly under Assets).
        /// </summary>
        private static string DeriveNamespace(string folderPath)
        {
            var asmdefFolder = FindNearestAsmdefFolder(folderPath, out var asmdefName);
            if (asmdefFolder == null)
                return SanitizeIdentifier(Path.GetFileName(folderPath.TrimEnd('/')));

            var root = AsmdefNameToNamespace(asmdefName);
            var relative = folderPath.Length > asmdefFolder.Length
                ? folderPath.Substring(asmdefFolder.Length).Trim('/')
                : string.Empty;

            if (relative.Length == 0)
                return root;

            var subSegments = relative.Split('/').Where(s => s.Length > 0).Select(SanitizeIdentifier);
            return root + "." + string.Join(".", subSegments);
        }

        private static string FindNearestAsmdefFolder(string folderPath, out string asmdefName)
        {
            var current = folderPath;
            while (!string.IsNullOrEmpty(current))
            {
                var asmdefGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset", new[] { current });
                var ownAsmdef = asmdefGuids
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => Path.GetDirectoryName(p)?.Replace('\\', '/') == current);

                if (ownAsmdef != null)
                {
                    var asmdefJson = File.ReadAllText(ownAsmdef);
                    asmdefName = JsonUtility.FromJson<AsmdefNameOnly>(asmdefJson).name;
                    return current;
                }

                var parent = Path.GetDirectoryName(current)?.Replace('\\', '/');
                if (parent == current || string.IsNullOrEmpty(parent))
                    break;
                current = parent;
            }

            asmdefName = null;
            return null;
        }

        /// <summary>Turns an assembly name like "com.hamersoft.pickle.Tests.PlayMode" into "HamerSoft.Pickle.Tests.PlayMode".</summary>
        private static string AsmdefNameToNamespace(string asmdefName)
        {
            if (asmdefName.StartsWith(PackageAssemblyPrefix))
            {
                var suffix = asmdefName.Substring(PackageAssemblyPrefix.Length).Trim('.');
                return suffix.Length == 0
                    ? PackageRootNamespace
                    : PackageRootNamespace + "." + string.Join(".", suffix.Split('.').Select(SanitizeIdentifier));
            }

            // Outside Pickle's own package: fall back to Pascal-casing each dot-separated segment as-is.
            return string.Join(".", asmdefName.Split('.').Select(SanitizeIdentifier));
        }

        private static string SanitizeIdentifier(string value)
        {
            var sb = new StringBuilder();
            foreach (var c in value)
            {
                if (char.IsLetterOrDigit(c) || c == '_')
                    sb.Append(c);
            }

            if (sb.Length == 0)
                return "_";

            if (char.IsDigit(sb[0]))
                sb.Insert(0, '_');

            return char.ToUpperInvariant(sb[0]) + sb.ToString()[1..];
        }

        [System.Serializable]
        private struct AsmdefNameOnly
        {
            public string name;
        }
    }
}
