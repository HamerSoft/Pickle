using UnityEngine;
using UnityEngine.UI;

namespace HamerSoft.Pickle.Samples.SphereDemo
{
    /// <summary>
    /// Wires the scene's one Button to one of two behaviours, decided purely by what's already in the scene:
    /// spawn a sphere if there isn't one yet (synchronous), or rotate the existing one (over several frames).
    /// This is the one "game" this demo plays, and the reason the two Gherkin scenarios need different kinds
    /// of step: the spawn is instantaneous, the rotation is not.
    /// </summary>
    public class GameController : MonoBehaviour
    {
        [SerializeField] Button m_Button;
        [SerializeField] float m_RotationDegrees = 90f;
        [SerializeField] float m_RotationDuration = 2f;

        /// <summary>Wires the button this controller drives. Called once, by the scene itself.</summary>
        public void Configure(Button button)
        {
            m_Button = button;
        }

        void Awake()
        {
            m_Button.onClick.AddListener(OnButtonPressed);
        }

        void OnButtonPressed()
        {
            var existing = FindObjectOfType<SphereMarker>();
            if (existing == null)
            {
                SphereFactory.Spawn(Vector3.zero);
                return;
            }

            existing.GetComponent<SphereRotator>().BeginRotate(m_RotationDegrees, m_RotationDuration);
        }
    }
}
