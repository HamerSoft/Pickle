# PickleIgnore and PickleDisabled Attributes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add `PickleIgnoreAttribute` (keeps a type out of `PickleFeatureRun`'s shared production registry while staying visible to direct scans) and `PickleDisabledAttribute` (takes a step/hook method or whole class out of service everywhere, with a mandatory reason surfaced on an otherwise-matching step).

**Architecture:** `AssemblyScanning.ScanAssemblyMethods` gains an optional per-type include filter, threaded through `StepRegistry.ScanAssembly`/`HookRegistry.ScanAssembly`; only `PickleFeatureRun.For` passes one (excluding `[PickleIgnore]` types). `PickleDisabledAttribute` is checked directly inside `StepRegistry.ScanMethod`/`HookRegistry.ScanMethod` on both the method and its declaring type, independent of the filter mechanism, since it must apply to every scan path.

**Tech Stack:** C#, NUnit (editor tests), `System.Reflection.Emit` for dynamic test fixtures (existing pattern in this test suite).

**Spec:** `docs/superpowers/specs/2026-11-15-pickle-ignore-and-disabled-attributes-design.md`

## Global Constraints

- Every existing call to `StepRegistry.ScanAssembly(Assembly)` / `HookRegistry.ScanAssembly(Assembly)` must keep compiling and behaving identically (new filter parameter defaults to `null` = include everything).
- `PickleIgnoreAttribute` and `PickleDisabledAttribute` both live in namespace `HamerSoft.Pickle.Editor.Discovery`.
- `PickleIgnoreAttribute`: `[AttributeUsage(AttributeTargets.Class)]`, no constructor arguments.
- `PickleDisabledAttribute`: `[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]`, constructor `PickleDisabledAttribute(string reason)`, read-only `string Reason` property.
- A method-level `[PickleDisabled]` reason takes precedence over a class-level one for that same method.
- `PickleIgnore` must never affect `StepRegistry.ScanType`/`HookRegistry`'s direct, single-type scans, or the no-filter `ScanAssembly` overload used by the registries' own tests.
- A disabled step's malformed pattern must still be reported via `InvalidDefinitions`/`PickleInvalidStepDefinitionException`, never silently dropped.

## Review Focus

- A `[PickleDisabled]` step with a malformed pattern must still surface through `InvalidDefinitions`, not be swallowed as "it's disabled so who cares." (Covered: Task 4, step 1's malformed-pattern test.)
- Two disabled bindings matching the same step text must produce one informative exception, not an unhandled crash or a silently-picked first match. (Covered: Task 4, step 1's multi-match test.)
- A method carrying its own `[PickleDisabled("x")]` on a class also carrying `[PickleDisabled("y")]` must report `"x"` for that method, not `"y"` or both concatenated wrongly. (Covered: Task 4, step 1's precedence test.)
- Scanning the same assembly twice on one registry instance with two different filters is dedup-keyed on the assembly alone, so the second call's filter is never consulted - this is intentional (never exercised in production, since `PickleFeatureRun.For` always scans into a fresh registry), but it must be spelled out on the public `ScanAssembly` methods themselves, not only on the internal `AssemblyScanning.ScanAssemblyMethods` that implements it. (Covered: Task 1, step 1's test pins the behavior; the final review added the public-doc callout on both registries' `ScanAssembly`.)
- A `[PickleIgnore]`-tagged type must still be reachable through `StepRegistry.ScanType`/a direct `ScanAssembly(Assembly)` call with no filter - only the filtered production path must exclude it. (Covered: Task 3, step 1's regression test.)

---

### Task 1: Optional type filter in assembly scanning

**Files:**
- Modify: `Editor/Discovery/AssemblyScanning.cs`
- Modify: `Editor/Discovery/StepRegistry.cs:104-107` (`ScanAssembly`)
- Modify: `Editor/Execution/HookRegistry.cs:48-51` (`ScanAssembly`)
- Test: `Tests/Editor/Discovery/AssemblyScanningTests.cs`
- Test: `Tests/Editor/Discovery/StepRegistryTests.cs`
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Produces: `AssemblyScanning.ScanAssemblyMethods(Assembly assembly, HashSet<Assembly> scanned, Action<MethodInfo> onMethod, Func<Type, bool> includeType = null)` - when `includeType` is non-null, a type is skipped entirely (none of its methods reach `onMethod`) unless `includeType(type)` returns `true`.
- Produces: `StepRegistry.ScanAssembly(Assembly asm, Func<Type, bool> includeType = null)`.
- Produces: `HookRegistry.ScanAssembly(Assembly asm, Func<Type, bool> includeType = null)`.

- [ ] **Step 1: Write the failing tests**

In `Tests/Editor/Discovery/AssemblyScanningTests.cs`, add (reuses the existing `EmitAssembly` helper in that file):

```csharp
[Test]
public void ScanAssemblyMethods_SkipsTypes_ExcludedByTheIncludeTypeFilter()
{
    var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }), ("TypeB", new[] { "MethodTwo" }));
    var seen = new List<string>();

    AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), m => seen.Add(m.Name),
        t => t.Name != "TypeB");

    Assert.AreEqual(new[] { "MethodOne" }, seen);
}

[Test]
public void ScanAssemblyMethods_WithNoIncludeTypeFilter_VisitsEveryType()
{
    var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }), ("TypeB", new[] { "MethodTwo" }));
    var seen = new List<string>();

    AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), m => seen.Add(m.Name));

    CollectionAssert.AreEquivalent(new[] { "MethodOne", "MethodTwo" }, seen);
}

[Test]
public void ScanAssemblyMethods_SecondCall_IgnoresADifferentIncludeTypeFilter_BecauseTheAssemblyIsAlreadyDeduped()
{
    // Pins existing, intentional dedup behavior: the HashSet guard is keyed on the assembly alone, so a
    // second call's filter (or lack of one) never gets a chance to run once the first call has scanned it.
    var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }), ("TypeB", new[] { "MethodTwo" }));
    var scanned = new HashSet<Assembly>();
    var seen = new List<string>();

    AssemblyScanning.ScanAssemblyMethods(assembly, scanned, m => seen.Add(m.Name), t => t.Name != "TypeB");
    AssemblyScanning.ScanAssemblyMethods(assembly, scanned, m => seen.Add(m.Name));

    Assert.AreEqual(new[] { "MethodOne" }, seen);
}
```

In `Tests/Editor/Discovery/StepRegistryTests.cs`, add:

```csharp
[Test]
public void ScanAssembly_WithAnIncludeTypeFilter_ExcludesBindingsFromFilteredOutTypes()
{
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(FakeSteps).Assembly, t => t != typeof(FakeSteps));

    Assert.IsFalse(registry.Bindings.Any(b => b.DeclaringType == typeof(FakeSteps)));
}
```

In `Tests/Editor/Execution/HookRegistryTests.cs`, add:

```csharp
[Test]
public void ScanAssembly_WithAnIncludeTypeFilter_ExcludesHooksFromFilteredOutTypes()
{
    FakeHooks.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanAssembly(typeof(FakeHooks).Assembly, t => t != typeof(FakeHooks));

    var e = registry.RunBeforeScenario(new ScenarioContainer());
    while (e.MoveNext()) { }

    Assert.IsEmpty(FakeHooks.Calls);
}
```

- [ ] **Step 2: Run the new tests to verify they fail**

Run the package's Editor test suite (Unity Test Runner, EditMode, or `Unity -runTests -testPlatform EditMode` against this package) filtered to `AssemblyScanningTests`, `StepRegistryTests`, `HookRegistryTests`.
Expected: the three new tests FAIL (no `includeType` parameter exists yet - compile error or missing-overload error), everything else still compiles and passes.

- [ ] **Step 3: Implement the filter**

In `AssemblyScanning.cs`, change `ScanAssemblyMethods` to accept `Func<Type, bool> includeType = null` and skip a type when `includeType != null && !includeType(type)`, before iterating its methods.

In `StepRegistry.cs`, change `ScanAssembly` to `public void ScanAssembly(Assembly asm, Func<Type, bool> includeType = null)` and forward `includeType` to `AssemblyScanning.ScanAssemblyMethods`.

In `HookRegistry.cs`, make the same change to its `ScanAssembly`.

- [ ] **Step 4: Run tests to verify they pass**

Run the same filtered test set.
Expected: PASS, and every pre-existing test in these three files still passes unmodified.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/AssemblyScanning.cs Editor/Discovery/StepRegistry.cs Editor/Execution/HookRegistry.cs \
  Tests/Editor/Discovery/AssemblyScanningTests.cs Tests/Editor/Discovery/StepRegistryTests.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: add an optional per-type include filter to assembly scanning"
```

---

### Task 2: `PickleIgnoreAttribute` and `PickleFeatureRun`'s filtered production scan

**Files:**
- Create: `Editor/Discovery/PickleIgnoreAttribute.cs`
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs:242-261` (`PickleFeatureRun.For`)
- Create: `Tests/Editor/Execution/PickleFeatureRunTests.cs`

**Interfaces:**
- Consumes: `StepRegistry.ScanAssembly(Assembly, Func<Type,bool>)`, `HookRegistry.ScanAssembly(Assembly, Func<Type,bool>)` (Task 1).
- Produces: `PickleIgnoreAttribute` (`[AttributeUsage(AttributeTargets.Class)]`, no members) in `HamerSoft.Pickle.Editor.Discovery`.
- Produces: `PickleFeatureRun.For` now excludes any type carrying `[PickleIgnore]` from the registries it builds and caches.

- [ ] **Step 1: Write the failing test**

Create `Tests/Editor/Execution/PickleFeatureRunTests.cs`. Use `System.Reflection.Emit` the same way `StepRegistryTests.EmitStepClass` and `AssemblyScanningTests.EmitAssembly` do, so the test assembly is fresh every run and never collides with `PickleFeatureRun`'s static, domain-lifetime cache:

```csharp
using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class PickleFeatureRunTests
    {
        [Test]
        public void Registry_ExcludesStepsFromAPickleIgnoredType_EvenThoughTheyCarryRealStepAttributes()
        {
            var assembly = EmitAssemblyWithOneIgnoredAndOneLiveStepClass();
            var run = new PickleFeatureRun("F", assembly);

            Assert.IsFalse(run.Registry.Bindings.Any(b => b.DeclaringType.Name == "IgnoredSteps"));
            Assert.IsTrue(run.Registry.Bindings.Any(b => b.DeclaringType.Name == "LiveSteps"));
        }

        static Assembly EmitAssemblyWithOneIgnoredAndOneLiveStepClass()
        {
            var name = new AssemblyName("PickleDynamicIgnore_" + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule(name.Name);

            DefineStepClass(module, "IgnoredSteps", "^an ignored step$", typeof(PickleIgnoreAttribute));
            DefineStepClass(module, "LiveSteps", "^a live step$", null);

            return assembly;
        }

        static void DefineStepClass(ModuleBuilder module, string typeName, string pattern, Type classAttribute)
        {
            var type = module.DefineType(typeName, TypeAttributes.Public | TypeAttributes.Class);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            if (classAttribute != null)
                type.SetCustomAttribute(new CustomAttributeBuilder(classAttribute.GetConstructor(Type.EmptyTypes), Array.Empty<object>()));

            var method = type.DefineMethod("Step", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            method.GetILGenerator().Emit(OpCodes.Ret);
            var given = typeof(GivenAttribute).GetConstructor(new[] { typeof(string) });
            method.SetCustomAttribute(new CustomAttributeBuilder(given, new object[] { pattern }));

            type.CreateType();
        }
    }
}
```

- [ ] **Step 2: Run the new test to verify it fails**

Run the Editor test suite filtered to `PickleFeatureRunTests`.
Expected: FAIL - `PickleIgnoreAttribute` does not exist yet (compile error).

- [ ] **Step 3: Implement `PickleIgnoreAttribute` and wire it into `PickleFeatureRun.For`**

Create `Editor/Discovery/PickleIgnoreAttribute.cs`:

```csharp
[AttributeUsage(AttributeTargets.Class)]
public sealed class PickleIgnoreAttribute : Attribute { }
```
(with the XML doc from the spec's Decisions section).

In `GherkinSuiteAttribute.cs`, change `PickleFeatureRun.For` to pass a filter to both `ScanAssembly` calls:

```csharp
registry.ScanAssembly(assembly, IsNotIgnored);
hooks.ScanAssembly(assembly, IsNotIgnored);
```

with a `static bool IsNotIgnored(Type type) => !type.IsDefined(typeof(PickleIgnoreAttribute), inherit: false);` added to `PickleFeatureRun`.

- [ ] **Step 4: Run test to verify it passes**

Run the same filtered test set.
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/PickleIgnoreAttribute.cs Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/PickleFeatureRunTests.cs
git commit -m "feat: add PickleIgnoreAttribute and exclude it from PickleFeatureRun's shared registry"
```

---

### Task 3: Tag `FakeSteps`/`FakeHooks` - close the card's actual hole

**Files:**
- Modify: `Tests/Editor/Discovery/StepRegistryTests.cs:10,19` (`FakeSteps`, `DuplicateFakeSteps`)
- Modify: `Tests/Editor/Execution/HookRegistryTests.cs:9` (`FakeHooks`)

**Interfaces:**
- Consumes: `PickleIgnoreAttribute` (Task 2).

- [ ] **Step 1: Write the failing test**

In `Tests/Editor/Discovery/StepRegistryTests.cs`, add:

```csharp
[Test]
public void FakeSteps_IsExcludedFromTheFilteredProductionScan_ButStillFoundByAPlainScanAssembly()
{
    var registry = new StepRegistry();
    registry.ScanAssembly(typeof(FakeSteps).Assembly, t => !t.IsDefined(typeof(PickleIgnoreAttribute), inherit: false));
    Assert.IsFalse(registry.Bindings.Any(b => b.DeclaringType == typeof(FakeSteps)));

    var plain = new StepRegistry();
    plain.ScanAssembly(typeof(FakeSteps).Assembly);
    Assert.IsTrue(plain.Bindings.Any(b => b.DeclaringType == typeof(FakeSteps)));
}
```

- [ ] **Step 2: Run test to verify it fails**

Run filtered to `StepRegistryTests`.
Expected: FAIL - the first assertion fails because `FakeSteps` is not yet tagged `[PickleIgnore]`.

- [ ] **Step 3: Tag the fixtures**

Add `[PickleIgnore]` above `class FakeSteps` and `class DuplicateFakeSteps` in `StepRegistryTests.cs`, and above `class FakeHooks` in `HookRegistryTests.cs`. Add the `using HamerSoft.Pickle.Editor.Discovery;` import to `HookRegistryTests.cs` if not already present (it is already present in `StepRegistryTests.cs`).

- [ ] **Step 4: Run tests to verify they pass**

Run the full Editor test suite for this package.
Expected: PASS - the new test passes, and every pre-existing test in `StepRegistryTests.cs`/`HookRegistryTests.cs`/`GherkinSuiteAttributeTests.cs` still passes unmodified (proving the plain `ScanAssembly` path these tests rely on is untouched).

- [ ] **Step 5: Commit**

```bash
git add Tests/Editor/Discovery/StepRegistryTests.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "fix: tag FakeSteps/FakeHooks with PickleIgnore so they can never leak into a real suite's shared registry"
```

---

### Task 4: `PickleDisabledAttribute` for steps

**Files:**
- Create: `Editor/Discovery/PickleDisabledAttribute.cs`
- Modify: `Editor/Discovery/StepRegistry.cs` (new `PickleDisabledStepException`, `ScanMethod`, `Match`)
- Test: `Tests/Editor/Discovery/StepRegistryTests.cs`

**Interfaces:**
- Produces: `PickleDisabledAttribute` (`[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]`, ctor `PickleDisabledAttribute(string reason)`, property `string Reason`) in `HamerSoft.Pickle.Editor.Discovery`.
- Produces: `AssemblyScanning.DisabledReason(MethodInfo method) -> string` (internal, checks the method then its declaring type) - Task 5 reuses this exact method for hooks.
- Produces: `PickleDisabledStepException : Exception`, public property `IReadOnlyList<StepBinding> DisabledBindings` (reuses `StepBinding`'s `Method`/`DeclaringType`/`Pattern`; the per-binding reason is read back off the method/class via `AssemblyScanning.DisabledReason`, so no new binding type is needed).
- Produces: `StepRegistry.Match` throws `PickleDisabledStepException` when no live binding matches `stepText` but at least one disabled one does.

- [ ] **Step 1: Write the failing tests**

In `Tests/Editor/Discovery/StepRegistryTests.cs`, add a new fixture class and tests:

```csharp
class StepsWithADisabledMethod
{
    [Given(@"^a disabled thing happens$"), PickleDisabled("flaky, see JIRA-123")]
    public void Disabled() { }

    [Given(@"^a live thing happens$")]
    public void Live() { }
}

[PickleDisabled("whole fixture retired")]
class StepsWithADisabledClass
{
    [Given(@"^a class-disabled thing happens$")]
    public void Method() { }
}

[PickleDisabled("class reason")]
class StepsWithAClassReasonAndAMethodOverride
{
    [Given(@"^the overridden thing happens$"), PickleDisabled("method reason wins")]
    public void Overridden() { }
}
```

```csharp
[Test]
public void Match_ThrowsPickleDisabledStepException_WithTheReason_ForAMethodLevelDisabledStep()
{
    var registry = new StepRegistry();
    registry.ScanType(typeof(StepsWithADisabledMethod));

    var thrown = Assert.Throws<PickleDisabledStepException>(() => registry.Match("a disabled thing happens"));
    StringAssert.Contains("flaky, see JIRA-123", thrown.Message);
    StringAssert.Contains(nameof(StepsWithADisabledMethod.Disabled), thrown.Message);
}

[Test]
public void Match_StillMatchesTheLiveStep_OnATypeWithOneDisabledMethod()
{
    var registry = new StepRegistry();
    registry.ScanType(typeof(StepsWithADisabledMethod));

    var binding = registry.Match("a live thing happens");
    Assert.AreEqual(nameof(StepsWithADisabledMethod.Live), binding.Method.Name);
}

[Test]
public void Match_ThrowsPickleDisabledStepException_ForEveryMethod_OnAClassLevelDisabledType()
{
    var registry = new StepRegistry();
    registry.ScanType(typeof(StepsWithADisabledClass));

    var thrown = Assert.Throws<PickleDisabledStepException>(() => registry.Match("a class-disabled thing happens"));
    StringAssert.Contains("whole fixture retired", thrown.Message);
}

[Test]
public void DisabledStep_IsNeverInBindings()
{
    var registry = new StepRegistry();
    registry.ScanType(typeof(StepsWithADisabledMethod));

    Assert.IsFalse(registry.Bindings.Any(b => b.Method.Name == nameof(StepsWithADisabledMethod.Disabled)));
}

[Test]
public void Match_WithAMalformedPatternOnADisabledStep_StillReportsItAsInvalid()
{
    var type = EmitDisabledStepClassWithAMalformedPattern();
    var registry = new StepRegistry();
    registry.ScanType(type);

    var invalid = registry.InvalidDefinitions.Single();
    Assert.AreEqual("Broken", invalid.Method.Name);
}
```

For the malformed-pattern-plus-disabled case, add a dynamic-emit helper next to the existing `EmitStepClass` in this file (disabled via a class-level `[PickleDisabled]` on the emitted type, same `CustomAttributeBuilder` approach `PickleFeatureRunTests.DefineStepClass` uses in Task 2):

```csharp
static Type EmitDisabledStepClassWithAMalformedPattern()
{
    var name = new AssemblyName("PickleDynamicDisabled_" + Guid.NewGuid().ToString("N"));
    var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
    var module = assembly.DefineDynamicModule(name.Name);
    var type = module.DefineType("DisabledDynamicSteps", TypeAttributes.Public | TypeAttributes.Class);
    type.DefineDefaultConstructor(MethodAttributes.Public);
    var disabled = typeof(PickleDisabledAttribute).GetConstructor(new[] { typeof(string) });
    type.SetCustomAttribute(new CustomAttributeBuilder(disabled, new object[] { "broken on purpose" }));

    var builder = type.DefineMethod("Broken", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
    builder.GetILGenerator().Emit(OpCodes.Ret);
    var given = typeof(GivenAttribute).GetConstructor(new[] { typeof(string) });
    builder.SetCustomAttribute(new CustomAttributeBuilder(given, new object[] { "a dynamic broken {int step" }));

    return type.CreateType();
}
```

Also add, using `StepsWithAClassReasonAndAMethodOverride` combined with a type carrying both a class- and method-level attribute on the SAME type (adjust the fixture above so the class itself also carries `[PickleDisabled("class reason")]`):

```csharp
[Test]
public void Match_UsesTheMethodsOwnReason_WhenBothTheMethodAndItsClassAreDisabled()
{
    var registry = new StepRegistry();
    registry.ScanType(typeof(StepsWithAClassReasonAndAMethodOverride));

    var thrown = Assert.Throws<PickleDisabledStepException>(() => registry.Match("the overridden thing happens"));
    StringAssert.Contains("method reason wins", thrown.Message);
    StringAssert.DoesNotContain("class reason", thrown.Message);
}
```

- [ ] **Step 2: Run the new tests to verify they fail**

Run filtered to `StepRegistryTests`.
Expected: FAIL - `PickleDisabledAttribute`/`PickleDisabledStepException` don't exist yet (compile error).

- [ ] **Step 3: Implement `PickleDisabledAttribute`, `PickleDisabledStepException`, and the registry changes**

Create `Editor/Discovery/PickleDisabledAttribute.cs`:

```csharp
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class PickleDisabledAttribute : Attribute
{
    public PickleDisabledAttribute(string reason) { Reason = reason; }
    public string Reason { get; }
}
```

In `AssemblyScanning.cs`, add a helper shared by both registries and the new exception (internal, same assembly):

```csharp
internal static string DisabledReason(MethodInfo method)
{
    if (method.GetCustomAttribute<PickleDisabledAttribute>() is { } onMethod)
        return onMethod.Reason;
    return method.DeclaringType?.GetCustomAttribute<PickleDisabledAttribute>()?.Reason;
}
```

In `StepRegistry.cs`:
- Add `private readonly List<StepBinding> _disabled = new List<StepBinding>();`.
- In `ScanMethod`, after compiling each `StepAttribute`'s pattern successfully: if `AssemblyScanning.DisabledReason(method)` is non-null, add to `_disabled` instead of `_bindings`; otherwise add to `_bindings` as today. (The malformed-pattern `catch` path is unchanged either way - disabled or not, a broken pattern still lands in `_invalid`.)
- In `Match`, between the existing "exactly one live match" branch and the `_invalid.Count > 0` check, add: compute `var disabledMatches = _disabled.Where(b => b.Pattern.IsMatch(stepText)).ToList();` and if non-empty, `throw new PickleDisabledStepException(stepText, disabledMatches);`.
- Add `PickleDisabledStepException` near the other exception types in this file, following `PickleAmbiguousStepException`'s `BuildMessage` pattern: list each disabled binding's `DeclaringType.FullName + "." + Method.Name` plus `AssemblyScanning.DisabledReason(binding.Method)`.

- [ ] **Step 4: Run tests to verify they pass**

Run filtered to `StepRegistryTests`.
Expected: PASS, and every pre-existing `StepRegistryTests` test still passes.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/PickleDisabledAttribute.cs Editor/Discovery/StepRegistry.cs Tests/Editor/Discovery/StepRegistryTests.cs
git commit -m "feat: add PickleDisabledAttribute for steps, surfacing the reason on an otherwise-matching step"
```

---

### Task 5: `PickleDisabledAttribute` for hooks

**Files:**
- Modify: `Editor/Execution/HookRegistry.cs:53-64` (`ScanMethod`)
- Test: `Tests/Editor/Execution/HookRegistryTests.cs`

**Interfaces:**
- Consumes: `PickleDisabledAttribute` and `AssemblyScanning.DisabledReason(MethodInfo)` (Task 4).

- [ ] **Step 1: Write the failing tests**

In `Tests/Editor/Execution/HookRegistryTests.cs`, add:

```csharp
class HooksWithADisabledMethod
{
    public static List<string> Calls = new();
    [BeforeScenario, PickleDisabled("broken on purpose")] public void DisabledBefore() => Calls.Add("disabled-before");
    [BeforeScenario] public void LiveBefore() => Calls.Add("live-before");
}

[PickleDisabled("whole fixture retired")]
class HooksWithADisabledClass
{
    public static List<string> Calls = new();
    [BeforeScenario] public void Before() => Calls.Add("before");
    [AfterScenario] public void After() => Calls.Add("after");
}
```

```csharp
[Test]
public void ScanAssembly_SkipsAMethodLevelDisabledHook_ButStillRunsTheLiveOne()
{
    HooksWithADisabledMethod.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(HooksWithADisabledMethod));

    var e = registry.RunBeforeScenario(new ScenarioContainer());
    while (e.MoveNext()) { }

    Assert.AreEqual(new[] { "live-before" }, HooksWithADisabledMethod.Calls);
}

[Test]
public void ScanAssembly_SkipsEveryHook_OnAClassLevelDisabledType()
{
    HooksWithADisabledClass.Calls.Clear();
    var registry = new HookRegistry();
    registry.ScanType(typeof(HooksWithADisabledClass));

    var before = registry.RunBeforeScenario(new ScenarioContainer());
    while (before.MoveNext()) { }
    var after = registry.RunAfterScenario(new ScenarioContainer());
    while (after.MoveNext()) { }

    Assert.IsEmpty(HooksWithADisabledClass.Calls);
}
```

Note: `HookRegistry` has no public `ScanType` yet (only `ScanAssembly`). Add one, mirroring `StepRegistry.ScanType`:

```csharp
public void ScanType(Type type)
{
    foreach (var method in type.GetMethods(AssemblyScanning.METHOD_FLAGS))
        ScanMethod(method);
}
```

- [ ] **Step 2: Run the new tests to verify they fail**

Run filtered to `HookRegistryTests`.
Expected: FAIL - `ScanType` doesn't exist and `[PickleDisabled]` hooks still get added (compile error, then behavioral failure once it compiles).

- [ ] **Step 3: Implement the hook-side changes**

In `HookRegistry.cs`:
- Add the `ScanType` method above.
- In `ScanMethod`, before the two `IsDefined` checks that add to `_beforeHooks`/`_afterHooks`: if `AssemblyScanning.DisabledReason(method) != null` (the same helper Task 4 added, reused as-is - no new check logic to write here), return without adding to either list.

- [ ] **Step 4: Run tests to verify they pass**

Run filtered to `HookRegistryTests`.
Expected: PASS, and every pre-existing `HookRegistryTests` test still passes.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/HookRegistry.cs Tests/Editor/Execution/HookRegistryTests.cs
git commit -m "feat: honor PickleDisabledAttribute for before/after-scenario hooks"
```

---

### Task 6: Close the board card

**Files:**
- Modify: `Pickle/boards/backlog/in-progress/guard-against-shared-registry-leaking-test-only-fixtures.md` -> move to `Pickle/boards/backlog/done/` (match whatever this board's existing convention is for a finished card - check how the most recently completed card was moved, e.g. `5af8d2f docs: move Feature File Browser card to done`).

- [ ] **Step 1: Move the card and record the resolution**

Move the file to the board's "done" column and add a short closing note (what was built: `PickleIgnoreAttribute` + `PickleDisabledAttribute`, referencing this plan's path) under its existing `## Open Questions` section or a new `## Resolution` section, following the style of other closed cards in this board.

- [ ] **Step 2: Commit**

```bash
git add Pickle/boards/backlog/
git commit -m "docs: move guard-against-shared-registry card to done"
```
