using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// Marks a method to run before each scenario. May return <c>void</c> or <see cref="IEnumerator"/>. With no
    /// tags, always runs; with tags, runs only when the scenario carries at least one of them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class BeforeScenarioAttribute : Attribute
    {
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }

        /// <summary>A boolean tag expression (and/or/not/parens) - mutually exclusive with the constructor's plain
        /// OR-list of tags; setting both on the same hook is logged and the hook is never registered.</summary>
        public string Expression { get; set; }

        /// <summary>With no <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.</summary>
        public BeforeScenarioAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
    }

    /// <summary>
    /// Marks a method to run after each scenario. May return <c>void</c> or <see cref="IEnumerator"/>. With no
    /// tags, always runs; with tags, runs only when the scenario carries at least one of them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class AfterScenarioAttribute : Attribute
    {
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }

        /// <summary>A boolean tag expression (and/or/not/parens) - mutually exclusive with the constructor's plain
        /// OR-list of tags; setting both on the same hook is logged and the hook is never registered.</summary>
        public string Expression { get; set; }

        /// <summary>With no <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.</summary>
        public AfterScenarioAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
    }

    /// <summary>
    /// Marks a method to run before each step. May return <c>void</c> or <see cref="IEnumerator"/>, and takes no
    /// parameters - it learns the current step via a constructor-injected <see cref="IStepContext"/>. With no
    /// tags, always runs; with tags, runs only when the scenario carries at least one of them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class BeforeStepAttribute : Attribute
    {
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }

        /// <summary>A boolean tag expression (and/or/not/parens) - mutually exclusive with the constructor's plain
        /// OR-list of tags; setting both on the same hook is logged and the hook is never registered.</summary>
        public string Expression { get; set; }

        /// <summary>With no <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.</summary>
        public BeforeStepAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
    }

    /// <summary>
    /// Marks a method to run after each step - whether that step passed, failed, or never ran because its own
    /// <see cref="BeforeStepAttribute"/> hook failed. May return <c>void</c> or <see cref="IEnumerator"/>, and
    /// takes no parameters - it learns the step and its outcome via a constructor-injected <see cref="IStepContext"/>.
    /// With no tags, always runs; with tags, runs only when the scenario carries at least one of them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class AfterStepAttribute : Attribute
    {
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }

        /// <summary>A boolean tag expression (and/or/not/parens) - mutually exclusive with the constructor's plain
        /// OR-list of tags; setting both on the same hook is logged and the hook is never registered.</summary>
        public string Expression { get; set; }

        /// <summary>With no <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.</summary>
        public AfterStepAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
    }

    /// <summary>
    /// Marks a method to run before each feature. May return <c>void</c> or <see cref="IEnumerator"/>. With no
    /// tags, always runs; with tags, runs only when the feature carries at least one of them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class BeforeFeatureAttribute : Attribute
    {
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }

        /// <summary>A boolean tag expression (and/or/not/parens) - mutually exclusive with the constructor's plain
        /// OR-list of tags; setting both on the same hook is logged and the hook is never registered.</summary>
        public string Expression { get; set; }

        /// <summary>With no <paramref name="tags"/>, always runs; with tags, runs only when the feature carries at least one of them.</summary>
        public BeforeFeatureAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
    }

    /// <summary>
    /// Marks a method to run after each feature. May return <c>void</c> or <see cref="IEnumerator"/>. With no
    /// tags, always runs; with tags, runs only when the feature carries at least one of them.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class AfterFeatureAttribute : Attribute
    {
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }

        /// <summary>A boolean tag expression (and/or/not/parens) - mutually exclusive with the constructor's plain
        /// OR-list of tags; setting both on the same hook is logged and the hook is never registered.</summary>
        public string Expression { get; set; }

        /// <summary>With no <paramref name="tags"/>, always runs; with tags, runs only when the feature carries at least one of them.</summary>
        public AfterFeatureAttribute(params string[] tags) => Tags = HookRegistry.NormalizeTags(tags);
    }

    /// <summary>Marks a method to run once before the whole Test Runner invocation - more precisely, once for
    /// every test assembly whose own <see cref="HookRegistry"/> has a hook like this (see
    /// <see cref="ScenarioRunner.RunBeforeTestRun"/>), for any Pickle feature file loaded in the current test
    /// mode (EditMode or PlayMode) - not only an assembly whose scenarios this particular run's own filter or
    /// category selection actually runs, and not only an assembly <see cref="PickleTagFilter"/> leaves anything
    /// in (see ADR 0027's "Consequences"). May return <c>void</c> or <see cref="IEnumerator"/>, but outside a
    /// running test there is no live coroutine pump, so an <see cref="IEnumerator"/> hook here never gets real
    /// frames - it is always run bounded/synchronous. A run has no tags, so this attribute has neither
    /// <c>Tags</c> nor <c>Expression</c>.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class BeforeTestRunAttribute : Attribute
    {
        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }
    }

    /// <summary>Marks a method to run once after the whole Test Runner invocation - the <c>[AfterTestRun]</c>
    /// counterpart to <see cref="BeforeTestRunAttribute"/>; see its own doc for the same caveats.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class AfterTestRunAttribute : Attribute
    {
        /// <summary>Hooks of the same kind run ascending by Order (default 0); ties keep discovery order.</summary>
        public int Order { get; set; }
    }

    /// <summary>A hook method that threw, together with the (unwrapped) exception it threw.</summary>
    public readonly struct HookFailure
    {
        public HookFailure(MethodInfo hook, Exception exception)
        {
            Hook = hook;
            Exception = exception;
        }

        // ReSharper disable once MemberCanBePrivate.Global
        public MethodInfo Hook { get; }
        public Exception Exception { get; }

        /// <summary>"DeclaringType.Method", for reports.</summary>
        public string HookName => Hook.DeclaringType?.Name + "." + Hook.Name;
    }

    /// <summary>
    /// Holds the <see cref="BeforeScenarioAttribute"/> and <see cref="AfterScenarioAttribute"/>
    /// methods found by scanning assemblies, and runs them against a scenario's container.
    /// </summary>
    public class HookRegistry
    {
        /// <summary>A hook method paired with the tags that scope it (empty: always runs).</summary>
        private readonly struct HookEntry
        {
            public HookEntry(MethodInfo method, IReadOnlyList<string> tags, int order = 0, string expression = null)
            {
                Method = method;
                Tags = tags;
                Order = order;
                CompiledExpression = expression == null ? null : TagExpression.Parse(expression);
            }

            public MethodInfo Method { get; }
            public IReadOnlyList<string> Tags { get; }
            public int Order { get; }
            public Func<IReadOnlyList<string>, bool> CompiledExpression { get; }
        }

        private readonly List<HookEntry> _beforeHooks = new List<HookEntry>();
        private readonly List<HookEntry> _afterHooks = new List<HookEntry>();
        private readonly List<HookEntry> _beforeSteps = new List<HookEntry>();
        private readonly List<HookEntry> _afterSteps = new List<HookEntry>();
        private readonly List<HookEntry> _beforeFeatures = new List<HookEntry>();
        private readonly List<HookEntry> _afterFeatures = new List<HookEntry>();
        private readonly List<HookEntry> _beforeTestRun = new List<HookEntry>();
        private readonly List<HookEntry> _afterTestRun = new List<HookEntry>();
        private readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();

        /// <summary>
        /// Collects every <see cref="BeforeScenarioAttribute"/> and <see cref="AfterScenarioAttribute"/>
        /// method in the assembly, on a type <paramref name="includeType"/> accepts (or every type, when
        /// <paramref name="includeType"/> is <c>null</c>). Scanning the same assembly twice has no additional effect
        /// - including with a different <paramref name="includeType"/>: the dedup guard is keyed on the assembly
        /// alone, before any filter runs, so a second call's filter is never consulted once the first has scanned it.
        /// </summary>
        public void ScanAssembly(Assembly asm, Func<Type, bool> includeType = null)
        {
            AssemblyScanning.ScanAssemblyMethods(asm, _scannedAssemblies, ScanMethod, includeType);
        }

        /// <summary>Adds every <see cref="BeforeScenarioAttribute"/>/<see cref="AfterScenarioAttribute"/> method declared on <paramref name="type"/>.</summary>
        public void ScanType(Type type)
        {
            foreach (var method in type.GetMethods(AssemblyScanning.METHOD_FLAGS))
            {
                ScanMethod(method);
            }
        }

        private void ScanMethod(MethodInfo method)
        {
            if (AssemblyScanning.DisabledReason(method) != null)
            {
                return;
            }

            var before = method.GetCustomAttribute<BeforeScenarioAttribute>(inherit: false);
            if (before != null)
            {
                TryRegister(_beforeHooks, "BeforeScenario", method, before.Tags, before.Order, before.Expression);
            }

            var after = method.GetCustomAttribute<AfterScenarioAttribute>(inherit: false);
            if (after != null)
            {
                TryRegister(_afterHooks, "AfterScenario", method, after.Tags, after.Order, after.Expression);
            }

            var beforeStep = method.GetCustomAttribute<BeforeStepAttribute>(inherit: false);
            if (beforeStep != null)
            {
                TryRegister(_beforeSteps, "BeforeStep", method, beforeStep.Tags, beforeStep.Order, beforeStep.Expression);
            }

            var afterStep = method.GetCustomAttribute<AfterStepAttribute>(inherit: false);
            if (afterStep != null)
            {
                TryRegister(_afterSteps, "AfterStep", method, afterStep.Tags, afterStep.Order, afterStep.Expression);
            }

            var beforeFeature = method.GetCustomAttribute<BeforeFeatureAttribute>(inherit: false);
            if (beforeFeature != null)
            {
                TryRegister(_beforeFeatures, "BeforeFeature", method, beforeFeature.Tags, beforeFeature.Order, beforeFeature.Expression);
            }

            var afterFeature = method.GetCustomAttribute<AfterFeatureAttribute>(inherit: false);
            if (afterFeature != null)
            {
                TryRegister(_afterFeatures, "AfterFeature", method, afterFeature.Tags, afterFeature.Order, afterFeature.Expression);
            }

            var beforeTestRun = method.GetCustomAttribute<BeforeTestRunAttribute>(inherit: false);
            if (beforeTestRun != null)
            {
                _beforeTestRun.Add(new HookEntry(method, Array.Empty<string>(), beforeTestRun.Order));
            }

            var afterTestRun = method.GetCustomAttribute<AfterTestRunAttribute>(inherit: false);
            if (afterTestRun != null)
            {
                _afterTestRun.Add(new HookEntry(method, Array.Empty<string>(), afterTestRun.Order));
            }
        }

        /// <summary>
        /// Adds <paramref name="method"/> to <paramref name="list"/> as a <paramref name="hookKindName"/> hook,
        /// unless <paramref name="tags"/> and <paramref name="expression"/> are both set (a conflict - logged,
        /// never registered) or <paramref name="expression"/> is malformed (<see cref="PickleTagExpressionException"/>
        /// - also logged, never registered). Either way, one bad hook definition can't abort the whole assembly
        /// scan, matching ADR 0015's "recorded, not thrown" precedent for a malformed [ParameterType].
        /// </summary>
        private static void TryRegister(List<HookEntry> list, string hookKindName, MethodInfo method,
            IReadOnlyList<string> tags, int order, string expression)
        {
            if (tags.Count > 0 && expression != null)
            {
                UnityEngine.Debug.LogError(
                    $"Pickle: [{hookKindName}] on {method.DeclaringType?.FullName}.{method.Name} has both Tags and an Expression - not registered.");
                return;
            }

            try
            {
                list.Add(new HookEntry(method, tags, order, expression));
            }
            catch (PickleTagExpressionException e)
            {
                UnityEngine.Debug.LogError(
                    $"Pickle: invalid [{hookKindName}] Expression on {method.DeclaringType?.FullName}.{method.Name} - {e.Message}");
            }
        }

        /// <summary>
        /// Registers <paramref name="method"/> as a before-scenario hook, without needing the attribute. With no
        /// <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.
        /// </summary>
        public void AddBeforeScenario(MethodInfo method, IReadOnlyList<string> tags = null, int order = 0, string expression = null) =>
            _beforeHooks.Add(new HookEntry(method, NormalizeTags(tags), order, expression));

        /// <summary>
        /// Registers <paramref name="method"/> as an after-scenario hook, without needing the attribute. With no
        /// <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.
        /// </summary>
        public void AddAfterScenario(MethodInfo method, IReadOnlyList<string> tags = null, int order = 0, string expression = null) =>
            _afterHooks.Add(new HookEntry(method, NormalizeTags(tags), order, expression));

        /// <summary>
        /// Registers <paramref name="method"/> as a before-step hook, without needing the attribute. With no
        /// <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.
        /// </summary>
        public void AddBeforeStep(MethodInfo method, IReadOnlyList<string> tags = null, int order = 0, string expression = null) =>
            _beforeSteps.Add(new HookEntry(method, NormalizeTags(tags), order, expression));

        /// <summary>
        /// Registers <paramref name="method"/> as an after-step hook, without needing the attribute. With no
        /// <paramref name="tags"/>, always runs; with tags, runs only when the scenario carries at least one of them.
        /// </summary>
        public void AddAfterStep(MethodInfo method, IReadOnlyList<string> tags = null, int order = 0, string expression = null) =>
            _afterSteps.Add(new HookEntry(method, NormalizeTags(tags), order, expression));

        /// <summary>
        /// Registers <paramref name="method"/> as a before-feature hook, without needing the attribute. With no
        /// <paramref name="tags"/>, always runs; with tags, runs only when the feature carries at least one of them.
        /// </summary>
        public void AddBeforeFeature(MethodInfo method, IReadOnlyList<string> tags = null, int order = 0, string expression = null) =>
            _beforeFeatures.Add(new HookEntry(method, NormalizeTags(tags), order, expression));

        /// <summary>
        /// Registers <paramref name="method"/> as an after-feature hook, without needing the attribute. With no
        /// <paramref name="tags"/>, always runs; with tags, runs only when the feature carries at least one of them.
        /// </summary>
        public void AddAfterFeature(MethodInfo method, IReadOnlyList<string> tags = null, int order = 0, string expression = null) =>
            _afterFeatures.Add(new HookEntry(method, NormalizeTags(tags), order, expression));

        /// <summary>Registers <paramref name="method"/> as a before-test-run hook, without needing the attribute.</summary>
        public void AddBeforeTestRun(MethodInfo method, int order = 0) =>
            _beforeTestRun.Add(new HookEntry(method, Array.Empty<string>(), order));

        /// <summary>Registers <paramref name="method"/> as an after-test-run hook, without needing the attribute.</summary>
        public void AddAfterTestRun(MethodInfo method, int order = 0) =>
            _afterTestRun.Add(new HookEntry(method, Array.Empty<string>(), order));

        /// <summary>
        /// Runs every before-scenario hook, in discovery order, pumping any coroutine hooks to completion. Stops at
        /// the first hook that throws and rethrows that hook's own exception (not a reflection wrapper).
        /// </summary>
        public IEnumerator RunBeforeScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags = null)
        {
            return RunAndRethrow(_beforeHooks, container, stopAtFirstFailure: true, scenarioTags ?? Array.Empty<string>());
        }

        /// <summary>
        /// Runs every after-scenario hook, in discovery order, pumping any coroutine hooks to completion. A failing
        /// hook does not stop the remaining after-hooks; the first failure is rethrown once they have all run.
        /// </summary>
        public IEnumerator RunAfterScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags = null)
        {
            return RunAndRethrow(_afterHooks, container, stopAtFirstFailure: false, scenarioTags ?? Array.Empty<string>());
        }

        /// <summary>Like <see cref="RunBeforeScenario(ScenarioContainer, IReadOnlyList{string})"/>, but reports a failure into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunBeforeScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)
        {
            return RunHooks(_beforeHooks, container, stopAtFirstFailure: true, scenarioTags, failures);
        }

        /// <summary>Like <see cref="RunAfterScenario(ScenarioContainer, IReadOnlyList{string})"/>, but reports failures into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunAfterScenario(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)
        {
            return RunHooks(_afterHooks, container, stopAtFirstFailure: false, scenarioTags, failures);
        }

        /// <summary>
        /// Runs every before-step hook, in discovery order, pumping any coroutine hooks to completion. Stops at
        /// the first hook that throws and rethrows that hook's own exception (not a reflection wrapper).
        /// </summary>
        public IEnumerator RunBeforeStep(ScenarioContainer container, IReadOnlyList<string> scenarioTags = null)
        {
            return RunAndRethrow(_beforeSteps, container, stopAtFirstFailure: true, scenarioTags ?? Array.Empty<string>());
        }

        /// <summary>
        /// Runs every after-step hook, in discovery order, pumping any coroutine hooks to completion. A failing
        /// hook does not stop the remaining after-step hooks; the first failure is rethrown once they have all run.
        /// </summary>
        public IEnumerator RunAfterStep(ScenarioContainer container, IReadOnlyList<string> scenarioTags = null)
        {
            return RunAndRethrow(_afterSteps, container, stopAtFirstFailure: false, scenarioTags ?? Array.Empty<string>());
        }

        /// <summary>Like <see cref="RunBeforeStep(ScenarioContainer, IReadOnlyList{string})"/>, but reports a failure into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunBeforeStep(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)
        {
            return RunHooks(_beforeSteps, container, stopAtFirstFailure: true, scenarioTags, failures);
        }

        /// <summary>Like <see cref="RunAfterStep(ScenarioContainer, IReadOnlyList{string})"/>, but reports failures into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunAfterStep(ScenarioContainer container, IReadOnlyList<string> scenarioTags, List<HookFailure> failures)
        {
            return RunHooks(_afterSteps, container, stopAtFirstFailure: false, scenarioTags, failures);
        }

        /// <summary>
        /// Runs every before-feature hook, in discovery order, pumping any coroutine hooks to completion. Stops at
        /// the first hook that throws and rethrows that hook's own exception (not a reflection wrapper).
        /// </summary>
        public IEnumerator RunBeforeFeature(ScenarioContainer container, IReadOnlyList<string> featureTags = null)
        {
            return RunAndRethrow(_beforeFeatures, container, stopAtFirstFailure: true, featureTags ?? Array.Empty<string>());
        }

        /// <summary>
        /// Runs every after-feature hook, in discovery order, pumping any coroutine hooks to completion. A failing
        /// hook does not stop the remaining after-feature hooks; the first failure is rethrown once they have all run.
        /// </summary>
        public IEnumerator RunAfterFeature(ScenarioContainer container, IReadOnlyList<string> featureTags = null)
        {
            return RunAndRethrow(_afterFeatures, container, stopAtFirstFailure: false, featureTags ?? Array.Empty<string>());
        }

        /// <summary>Like <see cref="RunBeforeFeature(ScenarioContainer, IReadOnlyList{string})"/>, but reports a failure into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunBeforeFeature(ScenarioContainer container, IReadOnlyList<string> featureTags, List<HookFailure> failures)
        {
            return RunHooks(_beforeFeatures, container, stopAtFirstFailure: true, featureTags, failures);
        }

        /// <summary>Like <see cref="RunAfterFeature(ScenarioContainer, IReadOnlyList{string})"/>, but reports failures into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunAfterFeature(ScenarioContainer container, IReadOnlyList<string> featureTags, List<HookFailure> failures)
        {
            return RunHooks(_afterFeatures, container, stopAtFirstFailure: false, featureTags, failures);
        }

        /// <summary>
        /// Runs every before-test-run hook, in discovery order, pumping any coroutine hooks to completion. Stops at
        /// the first hook that throws and rethrows that hook's own exception (not a reflection wrapper). A run has
        /// no tags, so every registered hook here always matches.
        /// </summary>
        public IEnumerator RunBeforeTestRun(ScenarioContainer container)
        {
            return RunAndRethrow(_beforeTestRun, container, stopAtFirstFailure: true, Array.Empty<string>());
        }

        /// <summary>
        /// Runs every after-test-run hook, in discovery order, pumping any coroutine hooks to completion. A failing
        /// hook does not stop the remaining after-test-run hooks; the first failure is rethrown once they have all run.
        /// </summary>
        public IEnumerator RunAfterTestRun(ScenarioContainer container)
        {
            return RunAndRethrow(_afterTestRun, container, stopAtFirstFailure: false, Array.Empty<string>());
        }

        /// <summary>Like <see cref="RunBeforeTestRun(ScenarioContainer)"/>, but reports a failure into <paramref name="failures"/> instead of throwing.</summary>
        internal IEnumerator RunBeforeTestRun(ScenarioContainer container, List<HookFailure> failures)
        {
            return RunHooks(_beforeTestRun, container, stopAtFirstFailure: true, Array.Empty<string>(), failures);
        }

        /// <summary>Like <see cref="RunAfterTestRun(ScenarioContainer)"/>, but reports every failure into <paramref name="failures"/> instead of throwing just the first.</summary>
        internal IEnumerator RunAfterTestRun(ScenarioContainer container, List<HookFailure> failures)
        {
            return RunHooks(_afterTestRun, container, stopAtFirstFailure: false, Array.Empty<string>(), failures);
        }

        private static IEnumerator RunAndRethrow(List<HookEntry> hooks, ScenarioContainer container, bool stopAtFirstFailure,
            IReadOnlyList<string> scenarioTags)
        {
            var failures = new List<HookFailure>();
            var run = RunHooks(hooks, container, stopAtFirstFailure, scenarioTags, failures);
            try
            {
                while (run.MoveNext())
                {
                    yield return run.Current;
                }
            }
            finally
            {
                (run as IDisposable)?.Dispose();
            }

            if (failures.Count > 0)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0].Exception).Throw();
            }
        }

        private static IEnumerator RunHooks(List<HookEntry> hooks, ScenarioContainer container, bool stopAtFirstFailure,
            IReadOnlyList<string> scenarioTags, List<HookFailure> failures)
        {
            // Snapshot so a hook registering another hook can't invalidate the iteration. OrderBy is a stable
            // sort, so hooks with equal Order (including every hook's default of 0) keep discovery order.
            foreach (var entry in hooks.ToArray().OrderBy(e => e.Order))
            {
                if (!Matches(entry, scenarioTags))
                {
                    continue;
                }

                var method = entry.Method;
                Exception failure = null;
                IEnumerator routine = null;
                try
                {
                    var instance = method.IsStatic ? null : container.Resolve(method.DeclaringType);
                    routine = CoroutineRunner.Invoke(method, instance, null) as IEnumerator;
                }
                catch (Exception e)
                {
                    failure = CoroutineRunner.Unwrap(e);
                }

                if (routine != null)
                {
                    var pump = CoroutineRunner.Run(routine, e => failure = e);
                    try
                    {
                        while (pump.MoveNext())
                        {
                            yield return pump.Current;
                        }
                    }
                    finally
                    {
                        (pump as IDisposable)?.Dispose();
                    }
                }

                if (failure != null)
                {
                    failures.Add(new HookFailure(method, failure));
                    if (stopAtFirstFailure)
                    {
                        yield break;
                    }
                }
            }
        }

        /// <summary>A hook with a compiled expression matches by evaluating it; otherwise a hook with no tags
        /// always runs, and a tagged hook runs when at least one of its tags is also one of <paramref name="scenarioTags"/>.</summary>
        private static bool Matches(HookEntry entry, IReadOnlyList<string> scenarioTags) =>
            entry.CompiledExpression != null
                ? entry.CompiledExpression(scenarioTags)
                : entry.Tags.Count == 0 || entry.Tags.Any(t => scenarioTags.Contains(t));

        /// <summary>
        /// Normalizes a raw hook tag list: a <c>null</c> <paramref name="tags"/> becomes an empty result (matching
        /// "no tags" behavior), <c>null</c> or empty-string entries are skipped rather than throwing, and every
        /// remaining entry has its leading <c>@</c> stripped via <see cref="ScenarioStepListBuilder.StripTagPrefix"/>.
        /// </summary>
        internal static IReadOnlyList<string> NormalizeTags(IEnumerable<string> tags) =>
            (tags ?? Array.Empty<string>())
            .Where(t => !string.IsNullOrEmpty(t))
            .Select(ScenarioStepListBuilder.StripTagPrefix)
            .ToArray();
    }
}
