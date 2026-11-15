using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    [PickleIgnore]
    class FakeSteps
    {
        [Given(@"^the player has (\d+) gold$")]
        public void GivenGold(int amount) { }

        [When(@"^the player walks (\d+) steps$")]
        public void WhenWalks(int steps) { }
    }

    [PickleIgnore]
    class DuplicateFakeSteps
    {
        [Given(@"^the player has (\d+) gold$")]
        public void AlsoGivenGold(int amount) { }
    }

    public class StepRegistryTests
    {
        [Test]
        public void Match_FindsBindingByPattern()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(FakeSteps).Assembly);
            // Uses a step only FakeSteps declares: DuplicateFakeSteps lives in this same
            // test assembly, so the shared "gold" step would be ambiguous here.
            var binding = registry.Match("the player walks 3 steps");
            Assert.AreEqual(typeof(FakeSteps), binding.DeclaringType);
        }

        [Test]
        public void Match_ThrowsPickleMissingStepException_WhenNothingMatches()
        {
            var registry = new StepRegistry();
            Assert.Throws<PickleMissingStepException>(() => registry.Match("nothing registered for this"));
        }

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

        [Test]
        public void ScanAssembly_WithAnIncludeTypeFilter_ExcludesBindingsFromFilteredOutTypes()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(FakeSteps).Assembly, t => t != typeof(FakeSteps));

            Assert.IsFalse(registry.Bindings.Any(b => b.DeclaringType == typeof(FakeSteps)));
        }

        [Test]
        public void Match_ThrowsPickleAmbiguousStepException_WhenTwoBindingsMatch()
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(FakeSteps).Assembly);
            registry.ScanAssembly(typeof(DuplicateFakeSteps).Assembly);
            Assert.Throws<PickleAmbiguousStepException>(() => registry.Match("the player has 5 gold"));
        }

        [Test]
        public void ScanType_WithOneMalformedPattern_DoesNotThrow_AndStillRegistersTheGoodStep()
        {
            var type = EmitStepClass(("GoodStep", "^a dynamic good step$"), ("BrokenStep", "a dynamic broken {int step"));
            var registry = new StepRegistry();

            Assert.DoesNotThrow(() => registry.ScanType(type));

            Assert.AreEqual(new[] { "GoodStep" }, registry.Bindings.Select(b => b.Method.Name).ToArray());
            var invalid = registry.InvalidDefinitions.Single();
            Assert.AreEqual("BrokenStep", invalid.Method.Name);
            Assert.AreEqual("a dynamic broken {int step", invalid.Pattern);
        }

        [Test]
        public void Match_WithAMalformedPatternRegistered_AndNoValidBindingMatches_FailsLoudly_NamingTheBrokenMethodAndPattern()
        {
            var type = EmitStepClass(("GoodStep", "^a dynamic good step$"), ("BrokenStep", "a dynamic broken {int step"));
            var registry = new StepRegistry();
            registry.ScanType(type);

            var thrown = Assert.Throws<PickleInvalidStepDefinitionException>(() => registry.Match("something no valid binding matches"));
            StringAssert.Contains(type.FullName + ".BrokenStep", thrown.Message);
            StringAssert.Contains("a dynamic broken {int step", thrown.Message);
        }

        [Test]
        public void Match_WithAMalformedPatternRegistered_StillMatchesAStepThatAValidBindingAlreadyCovers()
        {
            // One broken step definition elsewhere in the assembly must not fail every other scenario's steps.
            var type = EmitStepClass(("GoodStep", "^a dynamic good step$"), ("BrokenStep", "a dynamic broken {int step"));
            var registry = new StepRegistry();
            registry.ScanType(type);

            var binding = registry.Match("a dynamic good step");
            Assert.AreEqual("GoodStep", binding.Method.Name);
        }

        /// <summary>
        /// Builds a step class at runtime, so a deliberately malformed pattern never sits in this test assembly
        /// (where every other test's assembly scan would trip over it).
        /// </summary>
        static Type EmitStepClass(params (string method, string pattern)[] steps)
        {
            var name = new AssemblyName("PickleDynamicSteps_" + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule(name.Name);
            var type = module.DefineType("DynamicSteps", TypeAttributes.Public | TypeAttributes.Class);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            var given = typeof(GivenAttribute).GetConstructor(new[] { typeof(string) });
            foreach (var (method, pattern) in steps)
            {
                var builder = type.DefineMethod(method, MethodAttributes.Public, typeof(void), Type.EmptyTypes);
                builder.GetILGenerator().Emit(OpCodes.Ret);
                builder.SetCustomAttribute(new CustomAttributeBuilder(given, new object[] { pattern }));
            }
            return type.CreateType();
        }
    }
}
