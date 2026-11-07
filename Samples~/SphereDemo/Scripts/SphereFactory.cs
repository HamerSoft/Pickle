using UnityEngine;

namespace HamerSoft.Pickle.Samples.SphereDemo
{
    /// <summary>Builds the one kind of sphere this demo ever has: a primitive sphere carrying both
    /// <see cref="SphereMarker"/> and <see cref="SphereRotator"/>. Shared by <see cref="GameController"/>'s
    /// button handler and the "a sphere is in the scene" step, so both ways a sphere can appear are identical.</summary>
    public static class SphereFactory
    {
        public static GameObject Spawn(Vector3 position)
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Sphere";
            sphere.transform.position = position;
            sphere.AddComponent<SphereMarker>();
            sphere.AddComponent<SphereRotator>();
            return sphere;
        }
    }
}
