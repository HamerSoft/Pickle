using System;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// Takes a step or hook method - or every step/hook method on a class - out of service, everywhere, with a
    /// mandatory reason. Unlike <see cref="PickleIgnoreAttribute"/>, a disabled method is never matched/run,
    /// including by a direct <see cref="StepRegistry.ScanAssembly"/>/<see cref="StepRegistry.ScanType"/> call. A
    /// disabled step's pattern still compiles, so a step whose text would have matched it reports why instead of a
    /// bare "missing step". A method's own attribute takes precedence over one on its declaring class.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class PickleDisabledAttribute : Attribute
    {
        public PickleDisabledAttribute(string reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }
}
