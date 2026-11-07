using System.Collections;
using UnityEngine;

namespace HamerSoft.Pickle.Samples.SphereDemo
{
    /// <summary>Rotates its GameObject around the Y axis to a target angle over a fixed duration, one frame at a
    /// time - the part of this demo a step has to pump across frames rather than call synchronously.</summary>
    public class SphereRotator : MonoBehaviour
    {
        public bool IsRotating { get; private set; }

        public float CurrentYRotation => transform.eulerAngles.y;

        public void BeginRotate(float degrees, float duration)
        {
            StopAllCoroutines();
            StartCoroutine(RotateRoutine(degrees, duration));
        }

        IEnumerator RotateRoutine(float degrees, float duration)
        {
            IsRotating = true;
            var startY = transform.eulerAngles.y;
            var elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                transform.rotation = Quaternion.Euler(0f, startY + degrees * t, 0f);
                yield return null;
            }

            transform.rotation = Quaternion.Euler(0f, startY + degrees, 0f);
            IsRotating = false;
        }
    }
}
