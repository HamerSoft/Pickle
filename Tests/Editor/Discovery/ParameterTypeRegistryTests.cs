using System;
using System.Linq;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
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

    [PickleIgnore]
    class BuiltInNameParameterTypeSteps
    {
        [ParameterType("int", @"\d+")]
        private static int ParseInt(string value) => int.Parse(value);
    }

    [TestFixture]
    public class ParameterTypeRegistryTests
    {
        [TearDown]
        public void TearDown()
        {
            StepPatternCompiler.Unregister("gadget");
            StepPatternCompiler.Unregister("guid");
        }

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

        // Plain string literals, not nameof(...): WrongArgCount/WrongArgType/ReturnsVoid are private on
        // BadlyShapedParameterTypeSteps, so nameof(BadlyShapedParameterTypeSteps.WrongArgCount) here (a
        // different class) would fail to compile with CS0122 regardless of production code.
        [TestCase(nameof(BadlyShapedParameterTypeSteps.NotStatic))]
        [TestCase("WrongArgCount")]
        [TestCase("WrongArgType")]
        [TestCase("ReturnsVoid")]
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

        [Test]
        public void ScanType_ABuiltInNameConflict_IsRecordedAsInvalid_NotThrown()
        {
            // I-1: the attribute path must record a built-in-name conflict (StepPatternCompiler.Register's own
            // PickleParameterTypeConflictException), not let it escape and abort the scan - unlike the
            // direct-call path (ParameterTypesRegister_ABuiltInName_Throws above), which throws synchronously.
            var registry = new ParameterTypeRegistry();
            Assert.DoesNotThrow(() => registry.ScanType(typeof(BuiltInNameParameterTypeSteps)));
            Assert.IsTrue(registry.InvalidDefinitions.Any(d => d.Name == "int"));
        }

        [Test]
        public void ParameterTypesRegister_AMethodGroupReferencingAFrameworkMethod_IsScopedToTheCallingAssembly()
        {
            // Guid.Parse's own declaring type (System.Guid) lives in a framework assembly, not this test
            // assembly - scoping must be keyed on who called Register<T>, not on where the passed-in delegate's
            // target method happens to be declared, or this (very natural) registration style could never be
            // reused by a DataTableConverter.ToList<T>/ToObject<T> whose T lives in this same test assembly.
            ParameterTypes.Register<Guid>("guid", @"[0-9a-fA-F-]+", Guid.Parse);

            Assert.IsTrue(StepPatternCompiler.TryGetConverterForType(typeof(Guid), typeof(ParameterTypeRegistryTests).Assembly, out var converter));
            Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), converter("11111111-1111-1111-1111-111111111111"));
        }

        [Test]
        public void ScanType_TheSameMethod_ViaTwoSeparateRegistryInstances_IsIdempotent()
        {
            // I-5: two independently-obtained MethodInfo instances for "the same" method (one per freshly
            // constructed registry's own scan) must still be treated as the same source by
            // StepPatternCompiler.Register's idempotency check, not as a conflict - the one place Mono-vs-CoreCLR
            // reflection behavior around MethodInfo.Equals could plausibly differ.
            new ParameterTypeRegistry().ScanType(typeof(GadgetParameterTypeSteps));
            var second = new ParameterTypeRegistry();
            second.ScanType(typeof(GadgetParameterTypeSteps));
            Assert.IsEmpty(second.InvalidDefinitions);
        }
    }
}
