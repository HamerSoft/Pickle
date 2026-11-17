# Custom Cucumber Expression Parameter Types Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let a Pickle consumer define a named, typed Cucumber Expression parameter type (e.g. `{color}` mapping to a `Color` enum) two ways - `[ParameterType("color", @"red|green|blue")]` on a static converter method, discovered by assembly scanning like `[Given]`, or a direct `ParameterTypes.Register<T>(name, pattern, converter)` call - with the converted value actually reaching the step method's parameter, not the blind `Convert.ChangeType` attempt that would throw today.

**Architecture:** `StepPatternCompiler`'s existing built-in registry gains a `Register`/`TryGetConverter`/`Unregister` surface, kept as one process-wide singleton (matching `StepAttribute`'s own lazy, assembly-agnostic compile model - no per-test-assembly scoping). A new `ParameterTypeRegistry` (Discovery) scans for `[ParameterType]` methods the same way `StepRegistry`/`HookRegistry` scan for `[Given]`/`[BeforeScenario]`, and a small `ParameterTypes` static class offers the direct-call path - both feed the one `Register` method. `ArgumentExtractor.Convert` gains a converter lookup, falling back to today's `ChangeType` behavior for every built-in and raw-regex case, unchanged. `PickleFeatureRun.For` scans the new registry before `StepRegistry`/`HookRegistry`, inside its existing lock, so every `[Given]` pattern compiles against a registry that already knows every custom type.

**Tech Stack:** C# (Unity 2021.3+, Mono & CoreCLR backends), Unity Test Framework (NUnit), the vendored Cucumber Expressions library (`Plugins/CucumberExpressions.dll`), existing Pickle `Editor.Parsing`/`Editor.Discovery`/`Editor.Execution` namespaces.

**Spec:** `docs/superpowers/specs/2026-11-17-custom-parameter-types-design.md`

## Global Constraints

- One process-wide registry, additive only - no per-test-assembly scoping (non-goal; `StepAttribute.Compiled` has no per-assembly context to thread one through).
- Registering a built-in name (`int`, `float`, `word`, `string`) always throws, from both registration paths.
- Re-registering the exact same `(name, pattern, converter source)` is idempotent, not an error - `PickleFeatureRun.For` re-scans Pickle's shared built-ins assembly every time a new test assembly is first touched, so a `[ParameterType]` defined there gets re-scanned repeatedly over the life of the domain. "Same converter source" is the attribute method's `MethodInfo` (reflection's own `MethodInfo.Equals` already compares structurally) for the attribute path, or reference-equality of the wrapped delegate for the static-call path.
- Registering a genuinely different pattern or converter under an already-taken custom name always throws, immediately, from both paths.
- A malformed `[ParameterType]` method (not static, not exactly one `string` parameter, `void` return, or a registration conflict) is recorded on `ParameterTypeRegistry.InvalidDefinitions` during a scan - it never aborts the scan, exactly like `StepRegistry.InvalidDefinitions` already handles a malformed `[Given]` pattern.
- A custom type never participates in missing-step snippet generation (`UseForSnippets` is always `false` for a custom registration) - only the four built-ins do.
- Conversion: a registered custom type's converter result that is already assignable to the step's declared parameter type is used directly; otherwise `System.Convert.ChangeType` is tried as a secondary coercion (the same numeric-widening tolerance already given to every built-in conversion) before reporting a mismatch. Every other case (a built-in name, or no parameter type name at all) is **exactly** today's `ChangeType` behavior, unchanged.
- The registry's blanket-clear-everything capability is `private`, wired only to `[ClearCacheBetweenCodeLoads]` for CoreCLR domain-reload parity (ADR 0001) - never called from an ordinary test's `[TearDown]`. Ordinary test cleanup uses a scoped `Unregister(name)` that removes exactly one name, so no test can ever wipe out another test file's (or the real production scan's) registration by accident.
- Verify every task's tests against both a Mono editor (`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter <name>`) and a CoreCLR editor (`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter <name>`), per ADR 0001.

## Review Focus

- **Re-scanning the shared built-ins assembly when a second test assembly is first touched must not throw.** `PickleFeatureRun.For` builds a fresh `ParameterTypeRegistry` per distinct test assembly, but `StepAssembliesFor` always includes the one shared built-ins assembly - any `[ParameterType]` defined there gets re-registered against the single shared `StepPatternCompiler` singleton every time. Owned by Task 1.
- **Cross-file test-registry collisions.** `StepPatternCompiler`'s custom-type registry is one process-wide singleton shared by every test in the suite, including the real production scan `PickleFeatureRun.For` performs on `Tests.Editor`'s own assembly. Task 1/2/3's unit tests must use names (`widget`, `gadget`, `hue`) distinct from Task 4's one real end-to-end fixture name (`color`), and must clean up with the scoped `Unregister(name)` - never the blanket clear-everything capability - so no test can wipe out a registration another test (or the real production scan) still needs. Owned by Tasks 1-4 together; call out explicitly in each task's tests.
- **A converter whose result needs numeric-widening coercion, not an exact type match, must still succeed** (e.g. a converter returning `int` feeding a `long`-typed step parameter) - the same tolerance `ChangeType` already gives every built-in conversion. Owned by Task 3.
- **A malformed `[ParameterType]` method must not abort the rest of that assembly's scan** - one bad definition, one recorded failure, everything else (steps, hooks, other parameter types) keeps working, exactly like a malformed `[Given]` pattern already behaves. Owned by Task 2.
- **The real end-to-end path**: a `.feature` step using `{color}`, with a `[ParameterType]` definition and a `[Given]` consumer in the same test assembly, must compile and run correctly through the actual `GherkinSuiteAttribute.BuildFrom` → `PickleFeatureRun.For` → `ScenarioRunner.Run` pipeline - not just through each layer's own isolated unit tests. Owned by Task 4.

---

### Task 1: `StepPatternCompiler` gains a registerable, convertible custom-type surface

**Files:**
- Modify: `Editor/Parsing/StepPatternCompiler.cs`
- Test: `Tests/Editor/Parsing/StepPatternCompilerTests.cs`

**Interfaces:**
- Produces:
  - `internal static void StepPatternCompiler.Register(string name, string pattern, Func<string, object> converter, object source)` - throws `PickleParameterTypeConflictException` for a built-in name or a genuine conflict (different pattern or source under an already-taken name); no-ops (idempotent) for an exact `(name, pattern, source)` repeat, where "same source" is `object.Equals(existingSource, source)`.
  - `internal static bool StepPatternCompiler.TryGetConverter(string name, out Func<string, object> converter)`.
  - `internal static void StepPatternCompiler.Unregister(string name)` - removes exactly that name if present; no-op if absent. Safe for any test's `[TearDown]`.
  - `public class PickleParameterTypeConflictException : Exception` (new, same file).
  - `StepPatternCompiler.Registry`'s declared type stays `IParameterTypeRegistry` (unchanged for existing callers: `CompileStep`'s `CucumberExpression` constructor call, `MissingStepSnippetGenerator`'s `CucumberExpressionGenerator` call, and the existing `Registry.LookupByTypeName(...)` test assertions).
- Consumes: nothing new.

- [ ] **Step 1: Write the failing tests**

```csharp
[TearDown]
public void TearDown() => StepPatternCompiler.Unregister("widget");

[Test]
public void Register_ACustomParameterType_MakesItUsableInACucumberExpression()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
    var regex = StepPatternCompiler.Compile("the light turns {widget}");
    var match = regex.Match("the light turns red");
    Assert.IsTrue(match.Success);
    Assert.AreEqual("red", match.Groups[1].Value);
}

[Test]
public void Register_TheSameNamePatternAndSource_Twice_IsIdempotent()
{
    var source = new object();
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, source);
    Assert.DoesNotThrow(() => StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, source));
}

[Test]
public void Register_TheSameName_WithADifferentPatternOrSource_Throws()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
    Assert.Throws<PickleParameterTypeConflictException>(() =>
        StepPatternCompiler.Register("widget", "cyan|magenta", raw => raw, new object()));
}

[TestCase("int")]
[TestCase("float")]
[TestCase("word")]
[TestCase("string")]
public void Register_ABuiltInName_Throws(string builtInName)
{
    Assert.Throws<PickleParameterTypeConflictException>(() =>
        StepPatternCompiler.Register(builtInName, @"\d+", raw => raw, new object()));
}

[Test]
public void TryGetConverter_AfterRegistering_ReturnsTheRegisteredConverter()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw.ToUpperInvariant(), new object());
    Assert.IsTrue(StepPatternCompiler.TryGetConverter("widget", out var converter));
    Assert.AreEqual("RED", converter("red"));
}

[Test]
public void TryGetConverter_ForAnUnregisteredName_ReturnsFalse()
{
    Assert.IsFalse(StepPatternCompiler.TryGetConverter("no-such-widget", out _));
}

[Test]
public void Unregister_RemovesOnlyTheNamedRegistration()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
    StepPatternCompiler.Unregister("widget");
    Assert.IsFalse(StepPatternCompiler.TryGetConverter("widget", out _));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "StepPatternCompilerTests"`
Expected: FAIL to compile (`Register`/`TryGetConverter`/`Unregister`/`PickleParameterTypeConflictException` don't exist yet).

- [ ] **Step 3: Implement in `StepPatternCompiler.cs`**

Add `public class PickleParameterTypeConflictException : Exception { public PickleParameterTypeConflictException(string message) : base(message) { } }`.

Give `BuiltInParameterTypeRegistry` a private `Dictionary<string, (string Pattern, Func<string, object> Converter, object Source)> _custom` and a private `HashSet<string> _builtInNames` (the four constants already used to build the built-in list). Add:
- `public void Register(string name, string pattern, Func<string, object> converter, object source)`: throws `PickleParameterTypeConflictException` naming `name` if it's a built-in name; if `_custom` already has `name`, no-ops when `existing.Pattern == pattern && Equals(existing.Source, source)`, otherwise throws `PickleParameterTypeConflictException` naming the conflict; otherwise stores the entry and adds a small private `IParameterType` implementation (`RegexStrings = new[] { pattern }`, `Name = name`, `ParameterType = typeof(object)` - never read, since `UseForSnippets` is `false` - `Weight = 0`, `UseForSnippets = false`) to `_parameterTypes` so `CucumberExpression`'s compilation can find it via the existing `LookupByTypeName`/`GetParameterTypes`.
- `public bool TryGetConverter(string name, out Func<string, object> converter)`: looks up `_custom`.
- `public void Unregister(string name)`: removes from both `_custom` and `_parameterTypes` if present.
- `public void ClearCustomTypes()`: removes every custom entry from both (used only by Step 4 below).

Expose on `StepPatternCompiler` itself (delegating to the one `BuiltInParameterTypeRegistry` instance held in a new private static field, with `Registry`'s own declared type left as `IParameterTypeRegistry` pointing at the same instance):
```csharp
internal static void Register(string name, string pattern, Func<string, object> converter, object source) => ...
internal static bool TryGetConverter(string name, out Func<string, object> converter) => ...
internal static void Unregister(string name) => ...
```

- [ ] **Step 4: Add the CoreCLR domain-reload hook**

Add `using Unity.Scripting.LifecycleManagement;` under `#if UNITY_7000_0_OR_NEWER` (matching `ScenarioRunner.cs`/`GherkinSuiteAttribute.cs`'s existing pattern), change the class declaration to `public static partial class StepPatternCompiler` (partial is required by `[ClearCacheBetweenCodeLoads]`'s code generator - harmless on Mono, where the attribute doesn't exist), and add:

```csharp
#if UNITY_7000_0_OR_NEWER
[ClearCacheBetweenCodeLoads]
static void ClearCustomParameterTypesOnCodeReload() => _registry.ClearCustomTypes();
#endif
```

Add one `#if UNITY_7000_0_OR_NEWER`-gated test, matching `ScenarioRunnerTests.cs`'s existing `ClearPendingCleanupOnCodeReload_...` precedent exactly (reflection-invoke the private static method, assert the effect):

```csharp
#if UNITY_7000_0_OR_NEWER
[Test]
public void ClearCustomParameterTypesOnCodeReload_RemovesEveryCustomRegistration()
{
    StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
    var clear = typeof(StepPatternCompiler).GetMethod("ClearCustomParameterTypesOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
    clear.Invoke(null, null);
    Assert.IsFalse(StepPatternCompiler.TryGetConverter("widget", out _));
}
#endif
```

This test's own `TearDown` (Step 1) already un-registers `"widget"`, so even though this particular test's body clears *everything*, it only ever touches the one name this file's tests use - never a name another test file might have permanently registered.

- [ ] **Step 5: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors:
`unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "StepPatternCompilerTests"`
`unity test /home/plcbo/Projects/Unity/Pickle7Plus --editor-version 7000.0.0a12 --mode EditMode --filter "StepPatternCompilerTests"`
Expected: PASS on both (the `#if UNITY_7000_0_OR_NEWER` test only runs on the CoreCLR editor - confirm it's silently skipped, not failing, on Mono).

- [ ] **Step 6: Commit**

```bash
git add Editor/Parsing/StepPatternCompiler.cs Tests/Editor/Parsing/StepPatternCompilerTests.cs
git commit -m "feat: StepPatternCompiler's registry supports registering custom parameter types"
```

---

### Task 2: `[ParameterType]` attribute, `ParameterTypeRegistry` scanning, and the `ParameterTypes.Register<T>` direct-call API

**Files:**
- Create: `Editor/Discovery/ParameterTypeRegistry.cs`
- Test: `Tests/Editor/Discovery/ParameterTypeRegistryTests.cs`

**Interfaces:**
- Consumes: `StepPatternCompiler.Register`/`Unregister` (Task 1).
- Produces:
  - `[AttributeUsage(AttributeTargets.Method)] public sealed class ParameterTypeAttribute : Attribute` with `ParameterTypeAttribute(string name, string pattern)`, exposing `Name`/`Pattern`.
  - `public readonly struct InvalidParameterTypeDefinition` (`Method`, `Name`, `Error`, matching `InvalidStepDefinition`'s shape in `StepRegistry.cs`).
  - `public class PickleParameterTypeShapeException : Exception`.
  - `public class ParameterTypeRegistry` with `ScanAssembly(Assembly, Func<Type,bool> includeType = null)`, `ScanType(Type)` (both via `AssemblyScanning.ScanAssemblyMethods`/direct iteration, mirroring `StepRegistry`), and `IReadOnlyList<InvalidParameterTypeDefinition> InvalidDefinitions`.
  - `public static class ParameterTypes` with `public static void Register<T>(string name, string pattern, Func<string, T> converter)`.

- [ ] **Step 1: Write the failing tests**

```csharp
[PickleIgnore]
class GadgetParameterTypeSteps
{
    [ParameterType("gadget", @"red|green|blue")]
    private static string ParseGadget(string value) => value.ToUpperInvariant();
}

[PickleIgnore]
class BadlyShapedParameterTypeSteps
{
    [ParameterType("bad-instance", @"x")] public string NotStatic(string value) => value; // not static
    [ParameterType("bad-arity", @"x")] private static string WrongArgCount(string a, string b) => a; // wrong param count
    [ParameterType("bad-argtype", @"x")] private static string WrongArgType(int value) => value.ToString(); // not a string param
    [ParameterType("bad-return", @"x")] private static void ReturnsVoid(string value) { } // void return
}

[TestFixture]
public class ParameterTypeRegistryTests
{
    [TearDown]
    public void TearDown() => StepPatternCompiler.Unregister("gadget");

    [Test]
    public void ScanType_AValidParameterTypeMethod_RegistersItWithStepPatternCompiler()
    {
        var registry = new ParameterTypeRegistry();
        registry.ScanType(typeof(GadgetParameterTypeSteps));

        Assert.IsTrue(StepPatternCompiler.TryGetConverter("gadget", out var converter));
        Assert.AreEqual("RED", converter("red"));
        Assert.IsEmpty(registry.InvalidDefinitions);
    }

    [Test]
    public void ScanType_MalformedParameterTypeMethods_AreRecordedAsInvalid_NotThrown()
    {
        var registry = new ParameterTypeRegistry();
        Assert.DoesNotThrow(() => registry.ScanType(typeof(BadlyShapedParameterTypeSteps)));
        // Four malformed methods on this one type: not static, wrong arg count, wrong arg type, void return.
        Assert.AreEqual(4, registry.InvalidDefinitions.Count);
    }

    [TestCase(nameof(BadlyShapedParameterTypeSteps.NotStatic))]
    [TestCase(nameof(BadlyShapedParameterTypeSteps.WrongArgCount))]
    [TestCase(nameof(BadlyShapedParameterTypeSteps.WrongArgType))]
    [TestCase(nameof(BadlyShapedParameterTypeSteps.ReturnsVoid))]
    public void ScanType_EachMalformedParameterTypeMethod_IsIndividuallyRecorded(string methodName)
    {
        var registry = new ParameterTypeRegistry();
        registry.ScanType(typeof(BadlyShapedParameterTypeSteps));
        Assert.IsTrue(registry.InvalidDefinitions.Any(d => d.Method.Name == methodName),
            $"expected {methodName} to be recorded as an invalid definition");
    }

    [Test]
    public void ScanAssembly_WithAnIncludeTypeFilter_ExcludesFilteredOutTypes()
    {
        var registry = new ParameterTypeRegistry();
        registry.ScanAssembly(typeof(GadgetParameterTypeSteps).Assembly, t => t != typeof(GadgetParameterTypeSteps));
        Assert.IsFalse(StepPatternCompiler.TryGetConverter("gadget", out _));
    }

    [Test]
    public void ParameterTypesRegister_DirectCall_RegistersWithStepPatternCompiler()
    {
        ParameterTypes.Register<string>("gadget", @"red|green|blue", raw => raw.ToUpperInvariant());
        Assert.IsTrue(StepPatternCompiler.TryGetConverter("gadget", out var converter));
        Assert.AreEqual("RED", converter("red"));
    }

    [Test]
    public void ParameterTypesRegister_ABuiltInName_Throws()
    {
        Assert.Throws<PickleParameterTypeConflictException>(() =>
            ParameterTypes.Register<int>("int", @"\d+", raw => int.Parse(raw)));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "ParameterTypeRegistryTests"`
Expected: FAIL to compile (none of `ParameterTypeAttribute`/`ParameterTypeRegistry`/`ParameterTypes` exist yet).

- [ ] **Step 3: Implement `Editor/Discovery/ParameterTypeRegistry.cs`**

```csharp
[AttributeUsage(AttributeTargets.Method)]
public sealed class ParameterTypeAttribute : Attribute
{
    public string Name { get; }
    public string Pattern { get; }
    public ParameterTypeAttribute(string name, string pattern) { Name = name; Pattern = pattern; }
}
```

`InvalidParameterTypeDefinition` (readonly struct: `MethodInfo Method`, `string Name`, `Exception Error`, with a `ToString()` matching `InvalidStepDefinition`'s shape) and `PickleParameterTypeShapeException : Exception` (one-arg `string reason` constructor).

`ParameterTypeRegistry`: a `List<InvalidParameterTypeDefinition> _invalid`, a `HashSet<Assembly> _scannedAssemblies`. `ScanAssembly` delegates to `AssemblyScanning.ScanAssemblyMethods(asm, _scannedAssemblies, ScanMethod, includeType)`; `ScanType` iterates `type.GetMethods(AssemblyScanning.METHOD_FLAGS)` calling `ScanMethod`. `ScanMethod(MethodInfo method)`: skip if `AssemblyScanning.DisabledReason(method) != null`; read `method.GetCustomAttribute<ParameterTypeAttribute>(inherit: false)`, return if null; inside a `try`, validate the method is `static`, has exactly one parameter of type `string`, and a non-`void` return type (throw `PickleParameterTypeShapeException` with a clear reason for whichever check fails first), then call `StepPatternCompiler.Register(attribute.Name, attribute.Pattern, raw => method.Invoke(null, new object[] { raw }), method)`; in the `catch`, unwrap a `TargetInvocationException` to its inner exception (mirroring `StepRegistry.Unwrap`) and add `new InvalidParameterTypeDefinition(method, attribute.Name, unwrapped)`.

`ParameterTypes`: `public static void Register<T>(string name, string pattern, Func<string, T> converter) => StepPatternCompiler.Register(name, pattern, raw => (object)converter(raw), converter);`.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors (swap `--editor-version 2022.3.16f1` for `7000.0.0a12` and the project path for `/home/plcbo/Projects/Unity/Pickle7Plus`).
Expected: PASS on both.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ParameterTypeRegistry.cs Tests/Editor/Discovery/ParameterTypeRegistryTests.cs
git commit -m "feat: [ParameterType] attribute scanning and the ParameterTypes.Register<T> direct-call API"
```

---

### Task 3: `ArgumentExtractor` uses a registered converter, falling back to today's conversion

**Files:**
- Modify: `Editor/Discovery/ArgumentExtractor.cs`
- Test: `Tests/Editor/Discovery/ArgumentExtractorTests.cs`

**Interfaces:**
- Consumes: `StepPatternCompiler.TryGetConverter`/`Register`/`Unregister` (Task 1).
- Produces: no new public surface - `ArgumentExtractor.Convert`'s behavior changes as described in Global Constraints.

- [ ] **Step 1: Write the failing tests**

Add to the existing `FakeSteps` class in `ArgumentExtractorTests.cs`:
```csharp
public void GivenHue(Hue hue) { }
public void GivenHueAsLong(long value) { }
```
and a top-level `enum Hue { Red, Green, Blue }` in the test file.

```csharp
[SetUp]
public void SetUp() => StepPatternCompiler.Register("hue", "red|green|blue", raw => Enum.Parse(typeof(Hue), raw, ignoreCase: true), this);

[TearDown]
public void TearDown() => StepPatternCompiler.Unregister("hue");

[Test]
public void Extract_ACustomParameterType_UsesItsRegisteredConverter()
{
    var binding = new StepBinding(new Regex(@"the light turns (red|green|blue)"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenHue)), new[] { "hue" });
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns red", null, null));
    Assert.AreEqual(Hue.Red, args[0]);
}

[Test]
public void Extract_ACustomConverterResult_CoercesToAWiderNumericParameterType()
{
    StepPatternCompiler.Unregister("hue");
    StepPatternCompiler.Register("hue", @"\d+", raw => int.Parse(raw), this); // converter returns int
    var binding = new StepBinding(new Regex(@"the count is (\d+)"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenHueAsLong)), new[] { "hue" }); // parameter is long
    var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the count is 7", null, null));
    Assert.AreEqual(7L, args[0]);
}

[Test]
public void Extract_WhenACustomConverterThrows_ThrowsPickleStepArgumentMismatchException()
{
    StepPatternCompiler.Unregister("hue");
    StepPatternCompiler.Register("hue", "red|green|blue", raw => throw new InvalidOperationException("boom"), this);
    var binding = new StepBinding(new Regex(@"the light turns (red|green|blue)"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenHue)), new[] { "hue" });
    Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns red", null, null)));
}

[Test]
public void Extract_WhenACustomConverterResultCannotBeCoerced_ThrowsPickleStepArgumentMismatchException()
{
    StepPatternCompiler.Unregister("hue");
    StepPatternCompiler.Register("hue", "red|green|blue", raw => new object(), this); // not assignable, not convertible
    var binding = new StepBinding(new Regex(@"the light turns (red|green|blue)"),
        typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenHue)), new[] { "hue" });
    Assert.Throws<PickleStepArgumentMismatchException>(() =>
        ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns red", null, null)));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "ArgumentExtractorTests"`
Expected: FAIL (the first four new tests throw/assert wrong, since `Convert` doesn't consult the registry yet - the custom-type ones produce today's blind-`ChangeType` failure or wrong value instead of the expected one).

- [ ] **Step 3: Implement in `ArgumentExtractor.cs`**

Change the `Convert` call site (inside `Extract`'s loop) to also pass the capture's parameter type name:
```csharp
var typeName = binding.ParameterTypeNames != null && i < binding.ParameterTypeNames.Count ? binding.ParameterTypeNames[i] : null;
args[i] = Convert(binding, step, captures[i], parameters[i].ParameterType, typeName);
```

Change `Convert`'s signature to `private static object Convert(StepBinding binding, PickleStep step, string raw, Type target, string parameterTypeName)`. At its top, before the existing `ChangeType` logic: if `parameterTypeName != null && StepPatternCompiler.TryGetConverter(parameterTypeName, out var converter)`, invoke `converter(raw)` inside a `try`/`catch` (any exception becomes a `Mismatch` naming the parameter type and the converter's message); if the result is `target.IsInstanceOfType(result)`, return it directly; otherwise attempt `System.Convert.ChangeType(result, target, CultureInfo.InvariantCulture)` inside the same kind of `try`/`catch` (`InvalidCastException`/`FormatException`/`OverflowException`) already used below, and if that also fails, throw a `Mismatch` naming the parameter type, the converter's result type, and `target`. When `parameterTypeName` is null or has no registered converter, fall through to exactly today's `System.Convert.ChangeType(raw, target, ...)` logic, unchanged.

- [ ] **Step 4: Run the tests to verify they pass**

Run the same filter as Step 2 on both editors.
Expected: PASS on both.

- [ ] **Step 5: Commit**

```bash
git add Editor/Discovery/ArgumentExtractor.cs Tests/Editor/Discovery/ArgumentExtractorTests.cs
git commit -m "feat: ArgumentExtractor converts through a registered custom parameter type, falling back to ChangeType"
```

---

### Task 4: Wire `PickleFeatureRun.For` to scan parameter types before steps and hooks

**Files:**
- Modify: `Editor/Execution/GherkinSuiteAttribute.cs:255-274` (`PickleFeatureRun.For`)
- Test: `Tests/Editor/Execution/GherkinSuiteAttributeTests.cs`

**Interfaces:**
- Consumes: `ParameterTypeRegistry` (Task 2).
- Produces: no new public surface - `PickleFeatureRun.For` scans one more registry, in the same lock, before the existing two.

- [ ] **Step 1: Write the failing test**

Add to `GherkinSuiteAttributeTests.cs`:
```csharp
enum Color { Red, Green, Blue }

class ColorParameterTypeSteps
{
    public static Color? Captured;

    [ParameterType("color", @"red|green|blue")]
    private static Color ParseColor(string value) => (Color)Enum.Parse(typeof(Color), value, ignoreCase: true);

    [Given("the light turns {color}")]
    public void TheLightTurns(Color color) => Captured = color;
}

[Test]
public void BuildFrom_AStepUsingACustomParameterType_CompilesAndRunsWithTheRegisteredConverter()
{
    ColorParameterTypeSteps.Captured = null;
    var featurePath = WriteTempFeature(typeof(MarkerForTest).Assembly,
        "Feature: F\n  Scenario: One\n    Given the light turns red\n");
    try
    {
        var suites = new GherkinSuiteAttribute().BuildFrom(new TypeWrapper(typeof(MarkerForTest))).ToList();
        var test = (TestMethod)suites.Single(s => s.Name == "F").Tests.Single();

        var enumerator = (IEnumerator)test.Method.MethodInfo.Invoke(null, test.parms.OriginalArguments);
        while (enumerator.MoveNext()) { }

        Assert.AreEqual(Color.Red, ColorParameterTypeSteps.Captured);
    }
    finally { DeleteTempFeature(featurePath); }
}
```

`ColorParameterTypeSteps` is deliberately **not** `[PickleIgnore]`-marked - unlike this file's other fixtures, it must be picked up by the real production scan `PickleFeatureRun.For` performs on `Tests.Editor`'s own assembly, since that is exactly the path this test proves works. `"color"` is used nowhere else in the test suite (Tasks 1-3 use `widget`/`gadget`/`hue`) and is never explicitly unregistered - it is registered exactly once, by the real scan, and lives for the rest of the test run, the same way `PickleFeatureRun.Cache`'s own entries already do.

- [ ] **Step 2: Run the test to verify it fails**

Run: `unity test /home/plcbo/Projects/Unity/Pickle --editor-version 2022.3.16f1 --mode EditMode --filter "BuildFrom_AStepUsingACustomParameterType_CompilesAndRunsWithTheRegisteredConverter"`
Expected: FAIL (`ColorParameterTypeSteps.Captured` stays `null` - today's registry is never asked about `{color}` at all before the `[Given]` pattern compiles; the pattern itself fails to compile at scan time, which `GherkinSuiteAttribute.BuildFrom`'s own test-tree construction wouldn't yet surface - the failure shows up as the generated test method throwing or `Captured` never being set).

- [ ] **Step 3: Implement in `GherkinSuiteAttribute.cs`**

In `PickleFeatureRun.For` (around lines 255-274), add `var parameterTypes = new ParameterTypeRegistry();` alongside the existing `registry`/`hooks` locals, and inside the `foreach (var assembly in StepAssembliesFor(testAssembly))` loop, add `parameterTypes.ScanAssembly(assembly, IsNotIgnored);` as the **first** call in the loop body, before `registry.ScanAssembly(...)` and `hooks.ScanAssembly(...)` - all three calls stay inside the existing `lock (CacheLock)` block, unchanged otherwise. `parameterTypes` is a local, scanned for its side effect (populating `StepPatternCompiler`'s shared registry) and not stored anywhere - `StepAndHookRegistries` keeps holding only `StepRegistry`/`HookRegistry`, matching the design's accepted v1 limitation (no cross-registry diagnostic linking yet).

- [ ] **Step 4: Run the test to verify it passes**

Run the same filter as Step 2 on both editors, then the full `GherkinSuiteAttributeTests` fixture (no filter) to confirm no regression.
Expected: PASS on both.

- [ ] **Step 5: Commit**

```bash
git add Editor/Execution/GherkinSuiteAttribute.cs Tests/Editor/Execution/GherkinSuiteAttributeTests.cs
git commit -m "feat: PickleFeatureRun scans custom parameter types before steps and hooks"
```

---

### Task 5: ADR and architecture docs

**Files:**
- Create: `docs/adr/0015-custom-parameter-types.md`
- Modify: `docs/adr/README.md` (index row)
- Modify: `docs/ARCHITECTURE.md` (the step-pattern-compilation section, noting custom parameter types)

No new tests - this task records the decision Tasks 1-4 already implemented and verified.

- [ ] **Step 1: Write `docs/adr/0015-custom-parameter-types.md`**

Follow the existing four-part format (see `docs/adr/0014-tag-scoped-hooks.md`): **Context** (the hand-rolled-regex pain point, and the "no converter at all" gap found while investigating), **Decision** (one process-wide registry, two registration paths feeding one `Register` method, idempotent re-scan, loud on a real conflict, no built-in override, the `ArgumentExtractor` fallback-to-`ChangeType` behavior), **Consequences** (existing steps/built-ins are unaffected; a custom type can be defined without a hand-rolled regex-and-convert step body; the known v1 limitation that a malformed `[ParameterType]`'s root cause and the resulting "undefined parameter type" symptom aren't linked in the reported message), **References** (the spec at `docs/superpowers/specs/2026-11-17-custom-parameter-types-design.md` and the board card at `Pickle/boards/backlog/in-progress/support-registering-custom-cucumber-expression-parameter-types.md`).

- [ ] **Step 2: Add the row to `docs/adr/README.md`'s index table**

`| [0015](0015-custom-parameter-types.md) | Support registering custom Cucumber Expression parameter types | Accepted |`

- [ ] **Step 3: Update `docs/ARCHITECTURE.md`**

Find the section describing `StepPatternCompiler`/Cucumber Expression parameter types and add a sentence noting that a consumer can register a custom named parameter type (via `[ParameterType]` or `ParameterTypes.Register<T>`), with its own converter, alongside the four built-ins.

- [ ] **Step 4: Commit**

```bash
git add docs/adr/0015-custom-parameter-types.md docs/adr/README.md docs/ARCHITECTURE.md
git commit -m "docs: record the custom-parameter-types ADR and update the architecture note"
```
