using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using HamerSoft.Pickle.Editor.Reporting;
using UnityEngine;
#if UNITY_7000_0_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// What the currently running step is and how it turned out - resolvable via <see cref="ScenarioContainer"/>
    /// constructor injection the same way <see cref="BuiltInSteps.IStepClock"/> is. <see cref="ScenarioRunner"/>
    /// mutates the same instance in place before and after each step, so a <c>[BeforeStep]</c>/<c>[AfterStep]</c>
    /// hook or a step class holding an injected reference always sees the current step's state - but only for a
    /// synchronous read, or a read from within the hook/step's own pumped <see cref="IEnumerator"/>. A reference
    /// stashed and read later from outside that pump chain (an event handler, a delayed callback, a <c>Task</c>
    /// continuation) may by then reflect a later step, with no way to tell.
    /// </summary>
    public interface IStepContext
    {
        /// <summary>
        /// The step currently running (or that just ran, inside an <c>[AfterStep]</c> hook). <c>null</c> before
        /// the first step starts - including inside a <c>[BeforeScenario]</c> hook, since <see cref="IStepContext"/>
        /// is registered before those run. Holds the last step that ran, inside a trailing <c>[AfterScenario]</c> hook.
        /// </summary>
        PickleStep Step { get; }

        /// <summary><c>null</c> until this step's outcome is known; then whether it passed.</summary>
        bool? Passed { get; }

        /// <summary>The step's (or its failing <c>[BeforeStep]</c> hook's) exception, when <see cref="Passed"/> is <c>false</c>; otherwise <c>null</c>.</summary>
        Exception Failure { get; }

        /// <summary>Attaches raw bytes (e.g. a screenshot) to the step currently running - recorded on that step's
        /// own <see cref="PickleStepResult.Attachments"/>. Written to disk immediately (see <see cref="Reporting.AttachmentStore"/>).</summary>
        void Attach(byte[] data, string mediaType, string name = null);

        /// <summary>Attaches a file already on disk, inferring its media type from its extension. Like the
        /// byte-based overload, lands on the step currently running.</summary>
        void Attach(string filePath, string name = null);
    }

    /// <summary>
    /// What the running scenario is and how it's turned out so far - resolvable via <see cref="ScenarioContainer"/>
    /// constructor injection from any hook tier, the same way <see cref="IStepContext"/> already is.
    /// </summary>
    public interface IScenarioContext
    {
        /// <summary>The scenario's own stable test name (see <c>ScenarioStepListBuilder</c>).</summary>
        string Name { get; }

        /// <summary>Every tag this scenario carries (feature + scenario + Examples-row tags, stripped and deduplicated).</summary>
        IReadOnlyList<string> Tags { get; }

        /// <summary>
        /// <c>null</c> until the scenario's outcome is known - <c>true</c> inside a passing <c>[AfterScenario]</c>
        /// hook, <c>false</c> inside a failing one, and still <c>null</c> inside every <c>[BeforeScenario]</c> hook.
        /// Same read-safety caveat as <see cref="IStepContext"/>: safe to read synchronously or from within the
        /// hook/step's own pumped <see cref="IEnumerator"/> only - not from a reference stashed and read later.
        /// </summary>
        bool? Passed { get; }

        /// <summary>Attaches raw bytes (e.g. a screenshot) to the whole scenario - recorded on
        /// <see cref="PickleScenarioResult.Attachments"/>, not on any individual step's own. For a
        /// <c>[BeforeStep]</c>/<c>[AfterStep]</c> hook's own attachment, use <see cref="IStepContext.Attach(byte[], string, string)"/>
        /// instead. Written to disk immediately (see <see cref="Reporting.AttachmentStore"/>).</summary>
        void Attach(byte[] data, string mediaType, string name = null);

        /// <summary>Attaches a file already on disk, inferring its media type from its extension. Like the
        /// byte-based overload, lands on the whole scenario.</summary>
        void Attach(string filePath, string name = null);
    }

    /// <summary>
    /// Runs one <see cref="PickleScenarioCase"/>'s steps in order: a before-scenario hook pass, then each
    /// step (matched, argument-bound, invoked, and pumped if it returns a coroutine), then an after-scenario
    /// hook pass, recording the outcome to <see cref="ReportAccumulator"/> and rethrowing the first failure so
    /// the generated NUnit test fails normally.
    /// </summary>
    /// <remarks>
    /// <para>The after-scenario hooks always run and the result is always recorded: on success, on a step
    /// failure, and on a before-scenario hook failure. If the scenario's enumerator is abandoned part-way it is
    /// cleaned up when the enumerator is disposed or, if nobody disposes it (Unity's test runner does not
    /// dispose a timed-out test's enumerator), when the Test Runner reports the test (or the run) finished, or at
    /// the latest at the start of the next scenario, so its state cannot leak into that next scenario or into a
    /// later run's report. A failure inside a nested coroutine (<c>yield return Helper();</c>) is not an
    /// abandonment: <see cref="CoroutineRunner"/> pumps nested coroutines itself and catches it like any other.</para>
    /// <para>Failure precedence: the first failure wins and is the one rethrown - a before-hook failure (no steps
    /// run), otherwise the first failing step. An after-hook failure is rethrown only when nothing failed before
    /// it; otherwise it is recorded in the report alongside the original failure, which is left untouched.</para>
    /// </remarks>
    // partial: required by [ClearCacheBetweenCodeLoads]'s code generator (Unity analyzer UAC0031), even though
    // this class has no other part - harmless on Mono, where the attribute doesn't exist at all.
    public static partial class ScenarioRunner
    {
        private sealed class PickleStepContext : IStepContext
        {
            // The attachment folder key - feature + scenario, not the scenario name alone (see AttachmentFolderKey).
            private readonly string _attachmentFolder;

            // Lives for the whole scenario (one PickleStepContext instance is reused across every step) - never
            // reset per-step, unlike Attachments itself, so two attachments from two different steps in the same
            // scenario always get distinct file names rather than silently overwriting each other.
            private int _attachmentCount;

            public PickleStepContext(string attachmentFolder) => _attachmentFolder = attachmentFolder;
            public PickleStep Step { get; set; }
            public bool? Passed { get; set; }
            public Exception Failure { get; set; }
            public List<PickleAttachment> Attachments { get; set; } = new();

            public void Attach(byte[] data, string mediaType, string name = null) =>
                Attachments.Add(AttachmentStore.Save(_attachmentFolder, "step", _attachmentCount++, data, mediaType, name));

            public void Attach(string filePath, string name = null) =>
                Attachments.Add(AttachmentStore.SaveFromFile(_attachmentFolder, "step", _attachmentCount++, filePath, name));
        }

        private sealed class PickleScenarioContext : IScenarioContext
        {
            private int _attachmentCount;

            // The attachment folder key - kept separate from Name, which stays the scenario's own test name.
            private readonly string _attachmentFolder;

            public PickleScenarioContext(string name, IReadOnlyList<string> tags, string attachmentFolder)
            {
                Name = name;
                Tags = tags;
                _attachmentFolder = attachmentFolder;
            }

            public string Name { get; }
            public IReadOnlyList<string> Tags { get; }
            public bool? Passed { get; set; }
            public List<PickleAttachment> Attachments { get; } = new();

            public void Attach(byte[] data, string mediaType, string name = null) =>
                Attachments.Add(AttachmentStore.Save(_attachmentFolder, "scenario", _attachmentCount++, data, mediaType, name));

            public void Attach(string filePath, string name = null) =>
                Attachments.Add(AttachmentStore.SaveFromFile(_attachmentFolder, "scenario", _attachmentCount++, filePath, name));
        }

        /// <summary>
        /// The one flat folder name a scenario's attachments are written under: feature and scenario together.
        /// A scenario's test name alone is only deduplicated within its own feature's suite, so two features that
        /// each contain "Scenario: Happy path" would otherwise share a folder and overwrite each other's files.
        /// </summary>
        private static string AttachmentFolderKey(string featureName, string scenarioName) =>
            $"{featureName} - {scenarioName}";

        /// <summary>Scenario name/attachment-folder marker for a forced <c>[AfterFeature]</c> backstop run.</summary>
        private const string FORCED_AFTER_FEATURE_NAME = "[AfterFeature, forced]";

        /// <summary>Prefix of the report entry for a failed before-scenario hook ("[BeforeScenario] Type.Method").</summary>
        private const string BEFORE_HOOK_PREFIX = "[BeforeScenario] ";

        /// <summary>Prefix of the report entry for a failed after-scenario hook ("[AfterScenario] Type.Method").</summary>
        private const string AFTER_HOOK_PREFIX = "[AfterScenario] ";

        /// <summary>Prefix of the report entry for a failed before-step hook ("[BeforeStep] Type.Method: message").</summary>
        private const string BEFORE_STEP_HOOK_PREFIX = "[BeforeStep] ";

        /// <summary>Prefix of the report entry for a failed after-step hook ("[AfterStep] Type.Method (after: step text)").</summary>
        private const string AFTER_STEP_HOOK_PREFIX = "[AfterStep] ";

        /// <summary>Prefix of the report entry for a failed before-feature hook ("[BeforeFeature] Type.Method").</summary>
        private const string BEFORE_FEATURE_HOOK_PREFIX = "[BeforeFeature] ";

        /// <summary>Prefix of the report entry for a failed after-feature hook ("[AfterFeature] Type.Method").</summary>
        private const string AFTER_FEATURE_HOOK_PREFIX = "[AfterFeature] ";

        /// <summary>Report entry text marking a scenario that was stopped before it finished.</summary>
        public const string ABANDONED_STEP_TEXT = "[Scenario abandoned before it finished]";

        /// <summary>Report entry text added when an abandoned scenario's after-hooks had to be cut short.</summary>
        public static readonly string AfterHooksCutShortText =
            "The abandoned scenario's after-scenario hooks were stopped before they finished. (Outside a running " +
            "test they cannot wait for frames, so they get at most " + CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS +
            " steps.)";

        /// <summary>Report entry text added when a forced AfterFeature's own hooks had to be cut short (distinct
        /// from <see cref="AfterHooksCutShortText"/>, which is about AfterScenario hooks specifically).</summary>
        public static readonly string AfterFeatureHooksCutShortText =
            "The feature's after-feature hooks were stopped before they finished. (Outside a running test they " +
            "cannot wait for frames, so they get at most " + CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS + " steps.)";

        // Cleanup for a scenario that was started but never finished (abandoned and never disposed - e.g. a Unity
        // test timeout). Produces a routine that runs its outstanding after-hooks and records it.
        private static Func<IEnumerator> _pendingCleanup;

        // FullName of the NUnit test that was running the pending scenario (null if unknown), so a test-finished
        // callback only ever cleans up its own test's scenario, never one that is still live.
        private static string _pendingOwner;

        // A feature whose BeforeFeature has run but whose AfterFeature has not yet - paired with the exact
        // HookRegistry its scenario ran with (not feature.Hooks, which would re-trigger PickleFeatureRun's own
        // lazy assembly scan and could resolve a different registry). Populated/depopulated on the normal path
        // here; drained by Task 5's abandoned-scenario cleanup and run-end backstop.
        private static readonly Dictionary<PickleFeatureRun, HookRegistry> PendingAfterFeature = new Dictionary<PickleFeatureRun, HookRegistry>();

        private static void RegisterPendingAfterFeature(PickleFeatureRun feature, HookRegistry hooks) => PendingAfterFeature[feature] = hooks;

        // Returns whether this call is the one that actually removed the feature from the pending set (Dictionary.Remove's
        // own return value) - used as the single gate for "should I fire AfterFeature right now" at every call site, so
        // firing at most once per BeforeFeature is true by construction rather than depending on each site's own bookkeeping.
        private static bool UnregisterPendingAfterFeature(PickleFeatureRun feature) => PendingAfterFeature.Remove(feature);

        // The run-scoped DI tier (ADR-pending: run-wide hooks) and the one ScenarioContainer [BeforeTestRun]/
        // [AfterTestRun] hooks are resolved against for the whole run - built fresh at RunBeforeTestRun, so a
        // [BeforeTestRun] hook's own Register<T>() call is visible to [AfterTestRun] even with nothing put into
        // CurrentRunContainer itself.
        private static RunContainer _currentRunContainer;
        private static ScenarioContainer _runScenarioContainer;

        /// <summary>The current run's <see cref="RunContainer"/>, lazily created on first access - so a direct
        /// <see cref="Run"/> caller bypassing the Test Runner (e.g. this file's own tests) still gets a working
        /// instance, just without a real run boundary. <see cref="RunBeforeTestRun"/> resets it to a fresh
        /// instance at the start of every genuine Test Runner invocation.</summary>
        internal static RunContainer CurrentRunContainer => _currentRunContainer ??= new RunContainer();

        private static ScenarioContainer RunScenarioContainer()
        {
            if (_runScenarioContainer == null)
            {
                // Parented on a FeatureContainer wrapping CurrentRunContainer - not just given the RunContainer
                // instance directly - so Resolve's existing parent-fallback chain (ScenarioContainer ->
                // FeatureContainer -> RunContainer) reaches whatever a [BeforeTestRun] hook registered *into*
                // RunContainer, not only RunContainer itself. Without this, a sibling [AfterTestRun] class
                // constructor-injecting a type registered into RunContainer got a fresh, auto-constructed
                // instance instead of the real one - code review finding, fixed with a test (see
                // AfterTestRun_CanConstructorInject_WhatBeforeTestRunRegisteredIntoRunContainer).
                _runScenarioContainer = new ScenarioContainer(new FeatureContainer(CurrentRunContainer));
                _runScenarioContainer.Register(CurrentRunContainer);
            }

            return _runScenarioContainer;
        }

#if UNITY_7000_0_OR_NEWER
        [ClearCacheBetweenCodeLoads]
        static void ClearPendingCleanupOnCodeReload()
        {
            _pendingCleanup = null;
            _pendingOwner = null;
            PendingAfterFeature.Clear();
            _currentRunContainer = null;
            _runScenarioContainer = null;
        }
#endif

        /// <summary>
        /// Runs every participating test assembly's <see cref="HookRegistry.RunBeforeTestRun"/> exactly once each
        /// (deduplicated by registry identity - see <see cref="KnownHookRegistries"/>), against a fresh
        /// <see cref="CurrentRunContainer"/>/<see cref="RunScenarioContainer"/> pair for this run. Called from
        /// <see cref="HamerSoft.Pickle.Editor.Reporting.PrettyReportCallbacks.Callbacks.RunStarted"/>. A no-op
        /// (nothing logged, nothing recorded) when no known registry has a <c>[BeforeTestRun]</c> hook.
        /// </summary>
        public static void RunBeforeTestRun()
        {
            // Fresh pair for this run - a genuine Test Runner invocation always starts clean.
            _currentRunContainer = new RunContainer();
            _runScenarioContainer = null;

            foreach (var hooks in KnownHookRegistries())
            {
                RunBounded(RunLevelHookAndRecord(hooks, isBefore: true, "[BeforeTestRun]"));
            }
        }

        /// <summary>Like <see cref="RunBeforeTestRun"/>, for <c>[AfterTestRun]</c> hooks - called from
        /// <see cref="HamerSoft.Pickle.Editor.Reporting.PrettyReportCallbacks.Callbacks.RunFinished"/>.</summary>
        public static void RunAfterTestRun()
        {
            foreach (var hooks in KnownHookRegistries())
            {
                RunBounded(RunLevelHookAndRecord(hooks, isBefore: false, "[AfterTestRun]"));
            }
        }

        private static IEnumerable<HookRegistry> KnownHookRegistries() =>
            PickleFeatureRun.FeatureSuitesByFullName.Values.Select(r => r.Hooks).Distinct();

        // Mirrors RunAfterFeatureAndRecord's own pattern exactly: the failures-list overload reports EVERY
        // failing hook (not just the first - RunAndRethrow's public overload only ever rethrows failures[0],
        // which would silently drop a second or third failing [AfterTestRun] hook even though it still ran,
        // since stopAtFirstFailure is false for that tier), each logged and recorded by its own HookName. A
        // cut-short pump (RunBounded's bound reached, finished never set true, no failures recorded) gets its
        // own entry too - a run-level hook that merely stalls is not silently swallowed just because nothing
        // threw. RunStarted/RunFinished are synchronous void callbacks with no live coroutine pump, so a
        // [BeforeTestRun]/[AfterTestRun] hook that returns IEnumerator never gets real frames here, unlike
        // every other hook tier's normal path.
        private static IEnumerator RunLevelHookAndRecord(HookRegistry hooks, bool isBefore, string label)
        {
            var finished = false;
            var failures = new List<HookFailure>();
            var container = RunScenarioContainer();
            // RunHooks (which the failures-list overload is built on) never throws - it reports every failure
            // into `failures` itself and continues or stops per stopAtFirstFailure - so, matching
            // RunAfterFeatureAndRecord's own precedent for this exact shape, the routine is pumped directly,
            // with no extra CoroutineRunner.Run wrapping needed to catch a thrown exception.
            var routine = isBefore ? hooks.RunBeforeTestRun(container, failures) : hooks.RunAfterTestRun(container, failures);
            try
            {
                while (routine.MoveNext())
                    yield return routine.Current;
                finished = true;
            }
            finally
            {
                (routine as IDisposable)?.Dispose();

                var stepResults = new List<PickleStepResult>();
                foreach (var f in failures)
                {
                    stepResults.Add(new PickleStepResult($"{label} {f.HookName}", PickleStepStatus.Failed, f.Exception.Message));
                    Debug.LogError($"Pickle: {label} {f.HookName} failed: {f.Exception.Message}");
                    Debug.LogException(f.Exception);
                }

                if (!finished && failures.Count == 0)
                {
                    var message = $"{label} was cut short before it finished. (Outside a running test it cannot " +
                        $"wait for frames, so it gets at most {CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS} steps.)";
                    Debug.LogError($"Pickle: {message}");
                    stepResults.Add(new PickleStepResult(label, PickleStepStatus.Failed, message));
                }

                if (stepResults.Count > 0)
                {
                    ReportAccumulator.Record(new PickleScenarioResult
                    {
                        FeatureName = label,
                        ScenarioTestName = label,
                        Steps = stepResults
                    });
                }
            }
        }

        public static IEnumerator Run(PickleScenarioCase scenarioCase, string featureName, StepRegistry registry,
            ScenarioContainer container, HookRegistry hooks, PickleFeatureRun feature = null)
        {
            // A previous scenario abandoned without being disposed: finish it off here, where we can wait for frames.
            var previous = TakePendingCleanup();
            if (previous != null)
            {
                try
                {
                    while (previous.MoveNext())
                        yield return previous.Current;
                }
                finally
                {
                    (previous as IDisposable)?.Dispose();
                }
            }

            if (PickleDiagnostics.Enabled)
            {
                Debug.Log($"[Pickle] Scenario started: {scenarioCase.TestName}");
            }

            var stepResults = new List<PickleStepResult>();
            Exception failure = null;
            var afterHooksStarted = false;
            var recorded = false;
            PickleScenarioContext scenarioContext = null;

            void Record()
            {
                if (recorded)
                    return;
                recorded = true;
                var result = new PickleScenarioResult
                {
                    FeatureName = featureName,
                    ScenarioTestName = scenarioCase.TestName,
                    Steps = stepResults,
                    Attachments = scenarioContext?.Attachments ?? new List<PickleAttachment>()
                };
                ReportAccumulator.Record(result);

                if (PickleDiagnostics.Enabled)
                {
                    Debug.Log(
                        $"[Pickle] Scenario finished: {scenarioCase.TestName} - {(result.Passed ? "Passed" : "Failed")}");
                }
            }

            // Finishes this scenario after it was abandoned: runs its after-hooks unless they already started (if
            // they were cut off part-way they are not re-run), and records it as failed. Whoever drives this decides
            // whether frames are waited for (Run of the next scenario) or not (dispose, test/run end callbacks).
            IEnumerator Cleanup()
            {
                var finished = false;
                // Tracks which stage was running if the pump gets cut short, so the finally block can label it
                // correctly (AfterScenario vs. AfterFeature) instead of always blaming AfterScenario.
                var inAfterFeature = false;
                try
                {
                    stepResults.Add(new PickleStepResult(ABANDONED_STEP_TEXT, PickleStepStatus.Failed,
                        afterHooksStarted
                            ? "The scenario was stopped while its after-scenario hooks were running."
                            : "The scenario was stopped before it finished; its after-scenario hooks were run afterwards."));
                    if (!afterHooksStarted)
                    {
                        afterHooksStarted = true;
                        if (scenarioContext != null) scenarioContext.Passed = false;
                        var afterFailures = new List<HookFailure>();
                        var after = CoroutineRunner.Run(hooks.RunAfterScenario(container, scenarioCase.Tags, afterFailures),
                            e => stepResults.Add(new PickleStepResult(AFTER_HOOK_PREFIX, PickleStepStatus.Failed, e.Message)));
                        try
                        {
                            while (after.MoveNext())
                                yield return after.Current;
                        }
                        finally
                        {
                            (after as IDisposable)?.Dispose();
                            foreach (var f in afterFailures)
                                stepResults.Add(new PickleStepResult(AFTER_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed,
                                    f.Exception.Message));
                        }

                        // Unregistered before the pump, not after: if this pump is itself cut short by RunBounded's
                        // bound, the entry must not survive to be picked up (and re-fired) by a later
                        // RunPendingAfterFeatures() call - mirroring how TakePendingCleanup clears its own slot
                        // before invoking, not after. The Remove's own return value is the single gate for firing,
                        // alongside feature.MarkScenarioFinished(): both must hold, so a feature already fired via
                        // another path (the suite-level TestFinished trigger, or a race with RunPendingAfterFeatures)
                        // is never fired a second time here.
                        if (feature != null && feature.MarkScenarioFinished() && UnregisterPendingAfterFeature(feature))
                        {
                            inAfterFeature = true;
                            var afterFeatureFailures = new List<HookFailure>();
                            var afterFeature = hooks.RunAfterFeature(container, feature.FeatureTags, afterFeatureFailures);
                            try
                            {
                                while (afterFeature.MoveNext())
                                    yield return afterFeature.Current;
                            }
                            finally
                            {
                                (afterFeature as IDisposable)?.Dispose();
                                foreach (var f in afterFeatureFailures)
                                    stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed, f.Exception.Message));
                            }
                        }
                    }

                    finished = true;
                }
                finally
                {
                    if (!finished)
                        stepResults.Add(inAfterFeature
                            ? new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX, PickleStepStatus.Failed, AfterFeatureHooksCutShortText)
                            : new PickleStepResult(AFTER_HOOK_PREFIX, PickleStepStatus.Failed, AfterHooksCutShortText));
                    Record();
                }
            }

            Func<IEnumerator> cleanup = Cleanup;
            _pendingCleanup = cleanup;
            _pendingOwner = CurrentTestFullName();

            try
            {
                // Registered before the before-scenario hooks run (not just before the per-step loop) so a hook
                // class that mixes scenario- and step-level hooks and injects IStepContext resolves from either.
                var attachmentFolder = AttachmentFolderKey(featureName, scenarioCase.TestName);
                var stepContext = new PickleStepContext(attachmentFolder);
                container.Register<IStepContext>(stepContext);

                scenarioContext = new PickleScenarioContext(scenarioCase.TestName, scenarioCase.Tags, attachmentFolder);
                container.Register<IScenarioContext>(scenarioContext);

                if (feature != null && feature.MarkScenarioStarted())
                {
                    RegisterPendingAfterFeature(feature, hooks);
                    var beforeFeatureFailures = new List<HookFailure>();
                    var beforeFeature = hooks.RunBeforeFeature(container, feature.FeatureTags, beforeFeatureFailures);
                    try
                    {
                        while (beforeFeature.MoveNext())
                            yield return beforeFeature.Current;
                    }
                    finally
                    {
                        (beforeFeature as IDisposable)?.Dispose();
                    }

                    if (beforeFeatureFailures.Count > 0)
                    {
                        var f = beforeFeatureFailures[0];
                        stepResults.Add(new PickleStepResult(BEFORE_FEATURE_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed, f.Exception.Message));
                        failure = f.Exception;
                    }
                }

                if (failure == null)
                {
                    var beforeFailures = new List<HookFailure>();
                    var before = hooks.RunBeforeScenario(container, scenarioCase.Tags, beforeFailures);
                    try
                    {
                        while (before.MoveNext())
                            yield return before.Current;
                    }
                    finally
                    {
                        (before as IDisposable)?.Dispose();
                    }

                    if (beforeFailures.Count > 0)
                    {
                        var f = beforeFailures[0];
                        stepResults.Add(new PickleStepResult(BEFORE_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed, f.Exception.Message));
                        failure = f.Exception;
                    }
                    else
                    {
                        var stepIndex = 0;
                        for (; stepIndex < scenarioCase.Steps.Count; stepIndex++)
                        {
                            var step = scenarioCase.Steps[stepIndex];

                            if (PickleDiagnostics.Enabled)
                            {
                                Debug.Log($"[Pickle] Step: {step.Text}");
                            }

                            stepContext.Step = step;
                            stepContext.Passed = null;
                            stepContext.Failure = null;
                            stepContext.Attachments = new List<PickleAttachment>();

                            Exception stepOutcomeFailure = null;

                            var beforeStepFailures = new List<HookFailure>();
                            var beforeStep = hooks.RunBeforeStep(container, scenarioCase.Tags, beforeStepFailures);
                            try
                            {
                                while (beforeStep.MoveNext())
                                    yield return beforeStep.Current;
                            }
                            finally
                            {
                                (beforeStep as IDisposable)?.Dispose();
                            }

                            if (beforeStepFailures.Count > 0)
                            {
                                var f = beforeStepFailures[0];
                                stepOutcomeFailure = f.Exception;
                                stepResults.Add(new PickleStepResult(step.Text, PickleStepStatus.Failed,
                                    $"{BEFORE_STEP_HOOK_PREFIX}{f.HookName}: {f.Exception.Message}", stepContext.Attachments));
                            }
                            else
                            {
                                IEnumerator routine;
                                try
                                {
                                    var binding = registry.Match(step.Text);
                                    var args = ArgumentExtractor.Extract(binding, step);
                                    var instance = binding.Method.IsStatic ? null : container.Resolve(binding.DeclaringType);
                                    routine = CoroutineRunner.Invoke(binding.Method, instance, args) as IEnumerator;
                                }
                                catch (Exception e)
                                {
                                    stepOutcomeFailure = CoroutineRunner.Unwrap(e);
                                    if (stepOutcomeFailure is PickleMissingStepException missing)
                                        missing.Snippet = MissingStepSnippetGenerator.Generate(step.Keyword, step.Text);
                                    routine = null;
                                }

                                if (stepOutcomeFailure == null && routine != null)
                                {
                                    Exception stepFailure = null;
                                    var pump = CoroutineRunner.Run(routine, e => stepFailure = e);
                                    try
                                    {
                                        while (pump.MoveNext())
                                            yield return pump.Current;
                                    }
                                    finally
                                    {
                                        (pump as IDisposable)?.Dispose();
                                    }

                                    stepOutcomeFailure = stepFailure;
                                }

                                var status = stepOutcomeFailure == null ? PickleStepStatus.Passed
                                    : stepOutcomeFailure is PickleMissingStepException ? PickleStepStatus.Undefined
                                    : PickleStepStatus.Failed;
                                stepResults.Add(new PickleStepResult(step.Text, status, stepOutcomeFailure?.Message, stepContext.Attachments));
                            }

                            stepContext.Passed = stepOutcomeFailure == null;
                            stepContext.Failure = stepOutcomeFailure;
                            failure = stepOutcomeFailure;

                            var afterStepFailures = new List<HookFailure>();
                            var afterStep = hooks.RunAfterStep(container, scenarioCase.Tags, afterStepFailures);
                            try
                            {
                                while (afterStep.MoveNext())
                                    yield return afterStep.Current;
                            }
                            finally
                            {
                                (afterStep as IDisposable)?.Dispose();
                            }

                            foreach (var f in afterStepFailures)
                            {
                                stepResults.Add(new PickleStepResult($"{AFTER_STEP_HOOK_PREFIX}{f.HookName} (after: {step.Text})",
                                    PickleStepStatus.Failed, f.Exception.Message));
                                if (failure == null)
                                    failure = f.Exception;
                            }

                            if (failure != null)
                                break;
                        }

                        for (var remaining = stepIndex + 1; failure != null && remaining < scenarioCase.Steps.Count; remaining++)
                        {
                            stepResults.Add(new PickleStepResult(scenarioCase.Steps[remaining].Text, PickleStepStatus.Skipped, null));
                        }
                    }
                }

                // Past this point the abandoned-scenario cleanup must not run the after-hooks a second time (it
                // stays pending only to record the scenario, should it be abandoned during its after-hooks).
                afterHooksStarted = true;
                if (scenarioContext != null) scenarioContext.Passed = failure == null;

                var afterFailures = new List<HookFailure>();
                var after = hooks.RunAfterScenario(container, scenarioCase.Tags, afterFailures);
                try
                {
                    while (after.MoveNext())
                        yield return after.Current;
                }
                finally
                {
                    (after as IDisposable)?.Dispose();
                }

                foreach (var f in afterFailures)
                {
                    stepResults.Add(new PickleStepResult(AFTER_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed, f.Exception.Message));
                    if (failure == null)
                        failure = f.Exception;
                }

                // Unregistered before the pump, not after: see the matching comment on the abandoned-scenario
                // Cleanup() block above - the same cut-short-mid-pump leak applies here. The Remove's own return
                // value is the single gate for firing, alongside feature.MarkScenarioFinished(): both must hold.
                if (feature != null && feature.MarkScenarioFinished() && UnregisterPendingAfterFeature(feature))
                {
                    var afterFeatureFailures = new List<HookFailure>();
                    var afterFeature = hooks.RunAfterFeature(container, feature.FeatureTags, afterFeatureFailures);
                    try
                    {
                        while (afterFeature.MoveNext())
                            yield return afterFeature.Current;
                    }
                    finally
                    {
                        (afterFeature as IDisposable)?.Dispose();
                    }

                    foreach (var f in afterFeatureFailures)
                    {
                        stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed, f.Exception.Message));
                        if (failure == null)
                            failure = f.Exception;
                    }
                }
            }
            finally
            {
                // Reached normally, or early when the enumerator is disposed mid-scenario: either way the
                // after-hooks have run (or run now) and the result is recorded exactly once. Dispose cannot wait
                // for frames, so the bounded synchronous pump is the only option on that path.
                if (ReferenceEquals(_pendingCleanup, cleanup))
                {
                    _pendingCleanup = null;
                    _pendingOwner = null;
                }

                if (!afterHooksStarted)
                    RunBounded(Cleanup());
                Record();
            }

            if (failure != null)
            {
                // Preserve the step's own stack trace - the user's primary debugging signal.
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        /// <summary>
        /// Finishes off a scenario that was started but abandoned without being disposed (e.g. a Unity test
        /// timeout): runs its after-scenario hooks and records it as failed. A no-op when nothing is pending.
        /// <para>This runs without waiting for frames, bounded by <see cref="CoroutineRunner.MAX_SYNCHRONOUS_ITERATIONS"/>
        /// so an after-hook that waits on a later frame cannot hang the Editor (it is cut short and that is
        /// recorded). Called from the Test Runner's test-finished and run-finished callbacks; the start of the next
        /// scenario also finishes pending cleanup, but there it does wait for frames.</para>
        /// </summary>
        public static void RunPendingCleanup()
        {
            var pending = TakePendingCleanup();
            if (pending != null)
                RunBounded(pending);
        }

        /// <summary>
        /// Forces AfterFeature for every feature whose BeforeFeature ran but whose remaining scenarios will never
        /// finish normally on the normal in-<see cref="Run"/> path (filtered out, or the run was stopped) - the
        /// unconditional backstop beyond the normal end-of-Run and abandoned-scenario-cleanup paths. Called from two
        /// places: <see cref="PrettyReportCallbacks.Callbacks.TestFinished"/>, whenever a feature's own suite node
        /// finishes (the common, filter-correct trigger - fires promptly after that feature's last selected
        /// scenario, under any filter), and <see cref="PrettyReportCallbacks.Callbacks.RunFinished"/>, the final
        /// catch-all for a feature still pending when the whole run ends. Bounded the same way RunPendingCleanup is.
        /// </summary>
        internal static void RunPendingAfterFeatures()
        {
            foreach (var entry in PendingAfterFeature.ToArray())
            {
                RunBounded(RunAfterFeatureAndRecord(entry.Key, entry.Value));
            }
        }

        private static IEnumerator RunAfterFeatureAndRecord(PickleFeatureRun feature, HookRegistry hooks)
        {
            // Unregistered before the pump, not after: see the matching comment in Run's Cleanup() block - if this
            // pump is cut short by RunBounded's bound, the entry must not survive to be re-fired by a later
            // RunPendingAfterFeatures() call. The Remove's own return value is the single gate for firing: only
            // proceed if this call is the one that actually removed the feature from the pending set (it may
            // already be gone - fired via the suite-level TestFinished trigger, or a previous entry in this same
            // RunPendingAfterFeatures() sweep).
            if (!UnregisterPendingAfterFeature(feature))
                yield break;

            var stepResults = new List<PickleStepResult>();
            var failures = new List<HookFailure>();
            // Same baseline registrations RunPickleScenario's normal path gets (StepRegistry, IStepClock) plus
            // IStepContext, which BuildScenarioContainer can't register itself (PickleStepContext is private to
            // this class) - an [AfterFeature] hook class that mixes in an IStepContext constructor dependency
            // (see MixedScopeHooks for the precedent of mixing step/feature-level hooks on one class) must resolve
            // here exactly as it does on the normal path, not just when the run happens to go unfiltered.
            var container = feature.BuildScenarioContainer();
            // Keyed on the feature too, so two features' forced backstops never share one attachment folder.
            var attachmentFolder = AttachmentFolderKey(feature.FeatureName, FORCED_AFTER_FEATURE_NAME);
            container.Register<IStepContext>(new PickleStepContext(attachmentFolder));
            var scenarioContext = new PickleScenarioContext(FORCED_AFTER_FEATURE_NAME, feature.FeatureTags, attachmentFolder);
            container.Register<IScenarioContext>(scenarioContext);
            var finished = false;
            try
            {
                var after = hooks.RunAfterFeature(container, feature.FeatureTags, failures);
                try
                {
                    while (after.MoveNext())
                        yield return after.Current;
                }
                finally
                {
                    (after as IDisposable)?.Dispose();
                    foreach (var f in failures)
                    {
                        stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX + f.HookName, PickleStepStatus.Failed, f.Exception.Message));
                        // On the normal path an AfterFeature failure becomes the closing scenario's own NUnit
                        // failure (red in the Test Runner). Here the scenario that triggered this forced run has
                        // already finished (green) - a hook failure can never retroactively fail it, so it would
                        // otherwise only ever reach pickle-report.txt. Log it loudly so it's visible without
                        // having to go looking for that file.
                        UnityEngine.Debug.LogError(
                            $"Pickle: [AfterFeature] {f.HookName} failed for feature '{feature.FeatureName}' " +
                            "(forced after its triggering scenario's own test had already finished, so this " +
                            $"cannot fail that test - see pickle-report.txt): {f.Exception.Message}");
                        UnityEngine.Debug.LogException(f.Exception);
                    }
                }

                finished = true;
            }
            finally
            {
                // Matches Cleanup()'s own cut-short handling for the analogous abandoned-AfterScenario case: a
                // cut-short routine still gets exactly one recorded report entry, never skipped - and, for the
                // same invisible-failure reason as above, is also logged to the console.
                if (!finished)
                {
                    stepResults.Add(new PickleStepResult(AFTER_FEATURE_HOOK_PREFIX, PickleStepStatus.Failed, AfterFeatureHooksCutShortText));
                    UnityEngine.Debug.LogError(
                        $"Pickle: [AfterFeature] forced for feature '{feature.FeatureName}' was cut short: {AfterFeatureHooksCutShortText}");
                }

                // Now that this backstop fires on every filtered run (not just the rare whole-run-stopped case),
                // a feature with no matching AfterFeature hook at all must not get a fake "ran fine, nothing to
                // say" report entry - only record when there is something genuine to report (a failure, or a
                // cut-short pump).
                if (stepResults.Count > 0)
                {
                    ReportAccumulator.Record(new PickleScenarioResult
                    {
                        FeatureName = feature.FeatureName,
                        ScenarioTestName = FORCED_AFTER_FEATURE_NAME,
                        Steps = stepResults,
                        Attachments = scenarioContext.Attachments
                    });
                }
            }
        }

        /// <summary>
        /// Like <see cref="RunPendingCleanup"/>, but only when the pending scenario was started by the test named
        /// <paramref name="testFullName"/> - so a test-finished notification can never cut short a scenario that
        /// belongs to another (possibly still running) test.
        /// </summary>
        public static void RunPendingCleanupFor(string testFullName)
        {
            if (_pendingCleanup == null || _pendingOwner == null || _pendingOwner != testFullName)
                return;
            RunPendingCleanup();
        }

        private static IEnumerator TakePendingCleanup()
        {
            var pending = _pendingCleanup;
            _pendingCleanup = null;
            _pendingOwner = null;
            return pending?.Invoke();
        }

        private static string CurrentTestFullName()
        {
            try
            {
                return NUnit.Framework.TestContext.CurrentContext?.Test?.FullName;
            }
            catch (Exception)
            {
                return null; // no NUnit test is running (e.g. Run driven by hand)
            }
        }

        private static void RunBounded(IEnumerator cleanupRoutine)
        {
            try
            {
                // Cleanup() records the scenario itself, including when it is cut short (disposed) by the bound.
                CoroutineRunner.RunSynchronously(cleanupRoutine);
            }
            catch (Exception)
            {
                // Cleanup() catches every user failure; anything else here is a Pickle bug and must not escape
                // into a dispose or a Test Runner callback. The scenario was still recorded by Cleanup()'s finally.
            }
        }
    }
}