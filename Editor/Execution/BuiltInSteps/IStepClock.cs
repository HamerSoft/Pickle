namespace HamerSoft.Pickle.Editor.Execution.BuiltInSteps
{
    /// <summary>Abstracts the passage of time so retry loops like <see cref="EventuallySteps"/> can be tested deterministically.</summary>
    public interface IStepClock
    {
        float Now { get; }
    }
}
