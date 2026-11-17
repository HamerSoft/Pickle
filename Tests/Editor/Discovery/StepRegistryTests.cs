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

    [PickleIgnore]
    class StepsWithADisabledMethod
    {
        [Given(@"^a disabled thing happens$"), PickleDisabled("flaky, see JIRA-123")]
        public void Disabled() { }

        [Given(@"^a live thing happens$")]
        public void Live() { }
    }

    [PickleIgnore, PickleDisabled("whole fixture retired")]
    class StepsWithADisabledClass
    {
        [Given(@"^a class-disabled thing happens$")]
        public void Method() { }
    }

    [PickleIgnore, PickleDisabled("class reason")]
    class StepsWithAClassReasonAndAMethodOverride
    {
        [Given(@"^the overridden thing happens$"), PickleDisabled("method reason wins")]
        public void Overridden() { }
    }

    [PickleIgnore, PickleDisabled("reason A")]
    class StepsWithDisabledMatchA
    {
        [Given(@"^an ambiguous disabled thing happens$")]
        public void A() { }
    }

    [PickleIgnore, PickleDisabled("reason B")]
    class StepsWithDisabledMatchB
    {
        [Given(@"^an ambiguous disabled thing happens$")]
        public void B() { }
    }

    [PickleIgnore]
    class StepsWithANullReasonDisabledMethod
    {
        [Given(@"^a null reason disabled thing happens$"), PickleDisabled(null)]
        public void Disabled() { }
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
        public void PickleMissingStepException_Message_IsUnchanged_WhenSnippetIsNeverSet()
        {
            var exception = new PickleMissingStepException("a thing happens");
            Assert.AreEqual("No step definition matches step text: \"a thing happens\"", exception.Message);
        }

        [Test]
        public void PickleMissingStepException_Message_AppendsTheSnippet_WhenSnippetIsSet()
        {
            var exception = new PickleMissingStepException("a thing happens")
            {
                Snippet = "[Given(\"a thing happens\")]"
            };

            StringAssert.Contains("No step definition matches step text: \"a thing happens\"", exception.Message);
            StringAssert.Contains("[Given(\"a thing happens\")]", exception.Message);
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

        [Test]
        public void StepsWithADisabledMethod_IsExcludedFromTheFilteredProductionScan()
        {
            // Regression for the final-review finding: a test-only fixture with one live, undisabled method
            // must not leak into PickleFeatureRun's shared production registry just because it also happens to
            // carry a disabled one.
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(StepsWithADisabledMethod).Assembly, t => !t.IsDefined(typeof(PickleIgnoreAttribute), inherit: false));
            Assert.IsFalse(registry.Bindings.Any(b => b.DeclaringType == typeof(StepsWithADisabledMethod)));
        }

        [Test]
        public void Match_ListsEveryDisabledBinding_WhenMultipleDisabledBindingsMatchTheSameText()
        {
            var registry = new StepRegistry();
            registry.ScanType(typeof(StepsWithDisabledMatchA));
            registry.ScanType(typeof(StepsWithDisabledMatchB));

            var thrown = Assert.Throws<PickleDisabledStepException>(() => registry.Match("an ambiguous disabled thing happens"));
            Assert.AreEqual(2, thrown.DisabledBindings.Count);
            StringAssert.Contains("reason A", thrown.Message);
            StringAssert.Contains("reason B", thrown.Message);
        }

        [Test]
        public void Match_StillTreatsAsDisabled_WhenTheReasonIsNull()
        {
            var registry = new StepRegistry();
            registry.ScanType(typeof(StepsWithANullReasonDisabledMethod));

            Assert.Throws<PickleDisabledStepException>(() => registry.Match("a null reason disabled thing happens"));
        }

        [Test]
        public void Match_UsesTheMethodsOwnReason_WhenBothTheMethodAndItsClassAreDisabled()
        {
            var registry = new StepRegistry();
            registry.ScanType(typeof(StepsWithAClassReasonAndAMethodOverride));

            var thrown = Assert.Throws<PickleDisabledStepException>(() => registry.Match("the overridden thing happens"));
            StringAssert.Contains("method reason wins", thrown.Message);
            StringAssert.DoesNotContain("class reason", thrown.Message);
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

        /// <summary>A disabled step class with a malformed pattern, built fresh so the broken pattern never sits in this test assembly.</summary>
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
    }
}
