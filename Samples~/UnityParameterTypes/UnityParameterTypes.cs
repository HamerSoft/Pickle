using System.Globalization;
using System.Linq;
using HamerSoft.Pickle.Editor.Discovery;
using UnityEditor;
using UnityEngine;

namespace HamerSoft.Pickle.Samples.UnityParameterTypes
{
    /// <summary>
    /// Registers all ten Unity value-type Cucumber Expression parameter types from
    /// docs/UNITY_PARAMETER_TYPES.md, once, for the whole project - see that page for each type's
    /// literal syntax. Import this sample exactly once anywhere in your project; it then applies
    /// to every <c>.feature</c> step in every test assembly, with no per-assembly setup, because
    /// <see cref="ParameterTypes.Register{T}"/> writes into Pickle's one process-wide registry and
    /// runs here via <see cref="InitializeOnLoadMethodAttribute"/> - which always completes before
    /// any <c>[GherkinSuite]</c>-marked test assembly's steps are discovered.
    /// </summary>
    internal static class UnityParameterTypes
    {
        [InitializeOnLoadMethod]
        private static void RegisterAll()
        {
            ParameterTypes.Register<Vector2>("vector2", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)", ParseVector2);
            ParameterTypes.Register<Vector3>("vector3", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)", ParseVector3);
            ParameterTypes.Register<Vector2Int>("vector2int", @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*\)", ParseVector2Int);
            ParameterTypes.Register<Vector3Int>("vector3int", @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\)", ParseVector3Int);
            // Euler-angle degrees, not raw quaternion fields - see docs/UNITY_PARAMETER_TYPES.md#quaternion.
            ParameterTypes.Register<Quaternion>("quaternion", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)", ParseQuaternion);
            ParameterTypes.Register<Color>("color", @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?", ParseColor);
            ParameterTypes.Register<Color32>("color32", @"#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?", ParseColor32);
            ParameterTypes.Register<Rect>("rect", @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)", ParseRect);
            ParameterTypes.Register<RectInt>("rectint", @"\(\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\)", ParseRectInt);
            ParameterTypes.Register<LayerMask>("layermask", "\"[A-Za-z0-9_ ]+(?:,[A-Za-z0-9_ ]+)*\"", ParseLayerMask);
        }

        private static Vector2 ParseVector2(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return new Vector2(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        private static Vector3 ParseVector3(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return new Vector3(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        private static Vector2Int ParseVector2Int(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return new Vector2Int(
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                int.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        private static Vector3Int ParseVector3Int(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return new Vector3Int(
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                int.Parse(parts[1], CultureInfo.InvariantCulture),
                int.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        private static Quaternion ParseQuaternion(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return Quaternion.Euler(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        private static Color ParseColor(string raw)
        {
            ColorUtility.TryParseHtmlString(raw, out var color);
            return color;
        }

        private static Color32 ParseColor32(string raw)
        {
            ColorUtility.TryParseHtmlString(raw, out var color);
            return color;
        }

        private static Rect ParseRect(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return new Rect(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture),
                float.Parse(parts[3], CultureInfo.InvariantCulture));
        }

        private static RectInt ParseRectInt(string raw)
        {
            var parts = raw.Trim('(', ')').Split(',');
            return new RectInt(
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                int.Parse(parts[1], CultureInfo.InvariantCulture),
                int.Parse(parts[2], CultureInfo.InvariantCulture),
                int.Parse(parts[3], CultureInfo.InvariantCulture));
        }

        private static LayerMask ParseLayerMask(string raw)
        {
            var names = raw.Trim('"').Split(',').Select(n => n.Trim()).ToArray();
            return LayerMask.GetMask(names);
        }
    }
}
