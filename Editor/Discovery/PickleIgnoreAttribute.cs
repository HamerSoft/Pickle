using System;

namespace HamerSoft.Pickle.Editor.Discovery
{
    /// <summary>
    /// Excludes this type from the shared per-assembly registry <see cref="HamerSoft.Pickle.Editor.Execution.PickleFeatureRun"/>
    /// builds and caches for real scenario runs. The type is still found by a direct <see cref="StepRegistry.ScanAssembly"/>/
    /// <see cref="HamerSoft.Pickle.Editor.Execution.HookRegistry.ScanAssembly"/> call, so test-only fixtures used to
    /// exercise those scanners themselves keep working. Put this on step/hook classes that exist only to test Pickle's
    /// own scanning and must never become a live step/hook source for a real [GherkinSuite] in the same assembly.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class PickleIgnoreAttribute : Attribute { }
}
