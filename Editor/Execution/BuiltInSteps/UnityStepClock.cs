namespace HamerSoft.Pickle.Editor.Execution.BuiltInSteps
{
    /// <summary>Real-time <see cref="IStepClock"/> backed by <see cref="UnityEngine.Time.time"/>.</summary>
    public class UnityStepClock : IStepClock
    {
        public float Now => UnityEngine.Time.time;
    }
}
