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
    }
}
