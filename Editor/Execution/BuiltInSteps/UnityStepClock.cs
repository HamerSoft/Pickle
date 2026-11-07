namespace HamerSoft.Pickle.Editor.Execution.BuiltInSteps
{
    /// <summary>
    /// Real-time <see cref="IStepClock"/> backed by <see cref="UnityEngine.Time.realtimeSinceStartup"/>, which keeps
    /// advancing on wall-clock time in EditMode (no running game loop) and while <c>Time.timeScale</c> is 0 - unlike
    /// <see cref="UnityEngine.Time.time"/>, which would make an Eventually timeout never fire there.
    /// </summary>
    public class UnityStepClock : IStepClock
    {
        public float Now => UnityEngine.Time.realtimeSinceStartup;
    }
}
