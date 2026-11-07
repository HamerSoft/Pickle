using System.Collections;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HamerSoft.Pickle.Samples.SphereDemo
{
    /// <summary>Step definitions for <c>SphereDemo.feature</c>.</summary>
    public class SphereDemoSteps
    {
        [Given("the scene is empty")]
        public void GivenTheSceneIsEmpty()
        {
            Assert.IsNull(Object.FindObjectOfType<SphereMarker>(), "Expected no sphere in a freshly loaded scene.");
        }

        [Given("a sphere is in the scene")]
        public void GivenASphereIsInTheScene()
        {
            SphereFactory.Spawn(Vector3.zero);
        }

        /// <summary>
        /// Simulates a real UI click on the scene's one Button - through Unity's own event system, exactly as a
        /// player's click would - rather than calling the handler method directly.
        /// </summary>
        [When("I hit the button")]
        public void WhenIHitTheButton()
        {
            var button = Object.FindObjectOfType<Button>();
            Assert.IsNotNull(button, "Expected exactly one Button in the sample scene.");
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current),
                ExecuteEvents.pointerClickHandler);
        }

        [Then("a sphere spawns in the scene")]
        public void ThenASphereSpawnsInTheScene()
        {
            Assert.IsNotNull(Object.FindObjectOfType<SphereMarker>(), "Expected a sphere to have spawned.");
        }

        /// <summary>
        /// The one step in this demo that has to pump across frames: the rotation plays out over
        /// <paramref name="seconds"/> of real gameplay time, not within a single method call.
        /// </summary>
        [Then("the sphere rotates to {int} degrees over {float} seconds")]
        public IEnumerator ThenTheSphereRotatesToDegreesOverSeconds(int degrees, float seconds)
        {
            var rotator = Object.FindObjectOfType<SphereRotator>();
            Assert.IsNotNull(rotator, "Expected a sphere with a SphereRotator in the scene.");

            // A small grace period beyond the rotation's own duration, so an ordinary frame or two of overrun
            // isn't mistaken for the rotation never finishing.
            var deadline = seconds + 1f;
            var elapsed = 0f;
            while (rotator.IsRotating && elapsed < deadline)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(rotator.IsRotating, "Expected the rotation to have finished.");
            Assert.AreEqual(degrees, rotator.CurrentYRotation, 0.5f,
                "Expected the sphere to have rotated to the target angle.");
        }
    }
}
