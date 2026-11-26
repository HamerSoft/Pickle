using System;
using System.Reflection.Emit;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;
using UnityEngine;
#if UNITY_7000_0_OR_NEWER
using System.Reflection;
using HamerSoft.Pickle.Editor.Discovery;
#endif

namespace HamerSoft.Pickle.Tests.Editor.Parsing
{
    class Widget { }
    class Gadget { }

    public class StepPatternCompilerTests
    {
        [TearDown]
        public void TearDown()
        {
            StepPatternCompiler.Unregister("widget");
            StepPatternCompiler.Unregister("widget-two");
        }

        [Test]
        public void Compile_RawRegex_WhenPatternStartsWithCaret()
        {
            var regex = StepPatternCompiler.Compile(@"^the player has (\d+) gold$");
            Assert.IsTrue(regex.IsMatch("the player has 42 gold"));
        }

        [Test]
        public void Compile_CucumberExpression_WithTypedPlaceholders()
        {
            var regex = StepPatternCompiler.Compile("the player has {int} gold");
            var match = regex.Match("the player has 42 gold");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("42", match.Groups[1].Value);
        }

        [Test]
        public void Compile_RawRegex_WhenPatternOnlyEndsWithDollar()
        {
            var regex = StepPatternCompiler.Compile(@"the player has (\d+) gold$");
            var match = regex.Match("the player has 42 gold");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("42", match.Groups[1].Value);
        }

        [Test]
        public void Compile_RawRegex_ForTheSpecsOwnUnanchoredExample()
        {
            // The design spec's own example: no ^ or $, but (\d+) is regex-only syntax.
            var regex = StepPatternCompiler.Compile(@"the player has (\d+) gold");
            Assert.AreEqual("7", regex.Match("the player has 7 gold").Groups[1].Value);
            Assert.IsFalse(regex.IsMatch("then the player has 7 gold coins"), "a raw regex must match the whole step text");
        }

        [Test]
        public void Compile_RawRegex_IsAnchoredAtBothEnds()
        {
            var regex = StepPatternCompiler.Compile(@"^the player has (\d+) gold");
            Assert.IsFalse(regex.IsMatch("the player has 7 gold coins"));
        }

        [Test]
        public void Compile_CucumberExpression_WithOptionalText_IsStillACucumberExpression()
        {
            var regex = StepPatternCompiler.Compile("I have {int} cucumber(s)");
            Assert.IsTrue(regex.IsMatch("I have 1 cucumber"));
            Assert.IsTrue(regex.IsMatch("I have 3 cucumbers"));
        }

        [Test]
        public void Compile_CucumberExpression_EvenWhenItEndsWithALiteralDollarSign()
        {
            // "$" here is a price, not a regex end-anchor - the {int} placeholder must still expand.
            var regex = StepPatternCompiler.Compile("the price is {int}$");
            var match = regex.Match("the price is 5$");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("5", match.Groups[1].Value);
        }

        [Test]
        public void Compile_CucumberExpression_EvenWhenItStartsWithALiteralCaret()
        {
            var regex = StepPatternCompiler.Compile("^{int} is the price");
            var match = regex.Match("^5 is the price");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("5", match.Groups[1].Value);
        }

        [Test]
        public void Registry_MarksWordAsNotUseableForSnippets_ButKeepsTheOtherThreeTypesUseable()
        {
            Assert.IsFalse(StepPatternCompiler.Registry.LookupByTypeName("word").UseForSnippets);
            Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("int").UseForSnippets);
            Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("float").UseForSnippets);
            Assert.IsTrue(StepPatternCompiler.Registry.LookupByTypeName("string").UseForSnippets);
        }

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
        [TestCase("long")]
        [TestCase("double")]
        [TestCase("byte")]
        [TestCase("")]
        [TestCase("vector2")]
        [TestCase("vector2int")]
        [TestCase("vector3int")]
        [TestCase("quaternion")]
        [TestCase("color")]
        [TestCase("color32")]
        [TestCase("rect")]
        [TestCase("rectint")]
        [TestCase("layermask")]
        public void Register_ABuiltInName_Throws(string builtInName)
        {
            Assert.Throws<PickleParameterTypeConflictException>(() =>
                StepPatternCompiler.Register(builtInName, @"\d+", raw => raw, new object()));
        }

        [TestCase("long", typeof(long))]
        [TestCase("double", typeof(double))]
        [TestCase("byte", typeof(byte))]
        public void Registry_NewNumericBuiltIns_HaveTheExpectedParameterTypeAndAreNotUsedForSnippets(string name, Type expected)
        {
            var type = StepPatternCompiler.Registry.LookupByTypeName(name);
            Assert.AreEqual(expected, type.ParameterType);
            Assert.IsFalse(type.UseForSnippets);
        }

        [Test]
        public void CompileStep_Vector3Parameter_CompilesAndCaptures()
        {
            var compiled = StepPatternCompiler.CompileStep("the player moves to {vector3}");
            var match = compiled.Regex.Match("the player moves to (1, 2, 3)");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("(1, 2, 3)", match.Groups[1].Value);
        }

        [TestCase("vector2", "(-1.5, 2)")]
        [TestCase("vector3", "(-1.5, 2, 0)")]
        [TestCase("vector2int", "(-1, 2)")]
        [TestCase("vector3int", "(-1, 2, 0)")]
        [TestCase("quaternion", "(-90, 45, 0)")]
        [TestCase("color", "#FF0000")]
        [TestCase("color32", "#FF0000FF")]
        [TestCase("rect", "(-10, -20, 100, 50)")]
        [TestCase("rectint", "(-10, -20, 100, 50)")]
        [TestCase("layermask", "\"Default, UI\"")]
        public void CompileStep_EachUnityBuiltIn_CapturesExactlyOneGroupForItsOwnLiteral(string typeName, string literal)
        {
            // Every one of these regexes has inner capturing parens (one per tuple component, or none for
            // color/layermask) - the vendored CucumberExpression compiler must rewrite the inner ones to
            // non-capturing groups, or this single placeholder would report more than one captured value.
            var compiled = StepPatternCompiler.CompileStep($"the value is {{{typeName}}}");
            var match = compiled.Regex.Match($"the value is {literal}");
            Assert.IsTrue(match.Success, $"expected '{literal}' to match {{{typeName}}}");
            Assert.AreEqual(2, match.Groups.Count, $"expected exactly one capturing group for {{{typeName}}}");
            Assert.AreEqual(literal, match.Groups[1].Value);
        }

        [Test]
        public void TryGetConverter_Vector3_ConvertsPositiveAndNegativeComponents()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector3", out var converter));
            Assert.AreEqual(new UnityEngine.Vector3(1, 2, 3), converter("(1, 2, 3)"));
            Assert.AreEqual(new UnityEngine.Vector3(-1.5f, 2f, 0f), converter("(-1.5, 2, 0)"));
        }

        [Test]
        public void Register_Vector3_ThrowsTheBuiltInMessage()
        {
            var ex = Assert.Throws<PickleParameterTypeConflictException>(() =>
                StepPatternCompiler.Register("vector3", @"\d+", raw => raw, new object()));
            Assert.That(ex.Message, Does.Contain("built-in"));
        }

        [Test]
        public void TryGetConverter_Vector2_ConvertsPositiveAndNegativeComponents()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector2", out var converter));
            Assert.AreEqual(new Vector2(1, 2), converter("(1, 2)"));
            Assert.AreEqual(new Vector2(-1.5f, 2f), converter("(-1.5, 2)"));
        }

        [Test]
        public void TryGetConverter_Vector2Int_ConvertsPositiveAndNegativeComponents()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector2int", out var converter));
            Assert.AreEqual(new Vector2Int(1, 2), converter("(1, 2)"));
            Assert.AreEqual(new Vector2Int(-1, 2), converter("(-1, 2)"));
        }

        [Test]
        public void TryGetConverter_Vector3Int_ConvertsPositiveAndNegativeComponents()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("vector3int", out var converter));
            Assert.AreEqual(new Vector3Int(1, 2, 3), converter("(1, 2, 3)"));
            Assert.AreEqual(new Vector3Int(-1, 2, 0), converter("(-1, 2, 0)"));
        }

        [Test]
        public void TryGetConverter_Quaternion_ConvertsEulerDegrees()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("quaternion", out var converter));
            Assert.AreEqual(Quaternion.Euler(0, 90, 0), converter("(0, 90, 0)"));
        }

        [Test]
        public void TryGetConverter_Color_ConvertsSixAndEightDigitHex()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("color", out var converter));
            Assert.AreEqual(new Color(1f, 0f, 0f, 1f), converter("#FF0000"));
            Assert.AreEqual(0f, ((Color)converter("#FF000000")).a);
        }

        [Test]
        public void TryGetConverter_Color32_ConvertsSixDigitHex()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("color32", out var converter));
            Color32 expected = new Color(1f, 0f, 0f, 1f);
            Assert.AreEqual(expected, (Color32)converter("#FF0000"));
        }

        [Test]
        public void TryGetConverter_Rect_ConvertsPositionPlusSize()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("rect", out var converter));
            Assert.AreEqual(new Rect(0, 0, 100, 50), converter("(0, 0, 100, 50)"));
        }

        [Test]
        public void TryGetConverter_RectInt_ConvertsPositionPlusSize()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("rectint", out var converter));
            Assert.AreEqual(new RectInt(0, 0, 100, 50), converter("(0, 0, 100, 50)"));
        }

        [Test]
        public void TryGetConverter_LayerMask_TrimsSpaceAfterCommaAndReturnsBitwiseOr()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("layermask", out var converter));
            var defaultOnly = (LayerMask)converter("\"Default\"");
            var combined = (LayerMask)converter("\"Default, UI\"");
            Assert.AreEqual(LayerMask.GetMask("Default", "UI"), combined.value);
            Assert.AreNotEqual(0, defaultOnly.value);
            Assert.AreNotEqual(defaultOnly.value, combined.value);
        }

        [Test]
        public void TryGetConverter_LayerMask_UnknownNameThrows()
        {
            Assert.IsTrue(StepPatternCompiler.TryGetConverter("layermask", out var converter));
            Assert.Throws<ArgumentException>(() => converter("\"NotARealLayer\""));
        }

        [Test]
        public void CompileStep_AnonymousParameter_MatchesAnyText()
        {
            var compiled = StepPatternCompiler.CompileStep("I have {} things");
            CollectionAssert.AreEqual(new[] { "" }, compiled.ParameterTypeNames);
            var match = compiled.Regex.Match("I have anything at all things");
            Assert.IsTrue(match.Success);
            Assert.AreEqual("anything at all", match.Groups[1].Value);
        }

        [Test]
        public void Registry_AnonymousParameterType_IsObjectTypedAndNotUsedForSnippets()
        {
            var anonymous = StepPatternCompiler.Registry.LookupByTypeName("");
            Assert.AreEqual(typeof(object), anonymous.ParameterType);
            Assert.IsFalse(anonymous.UseForSnippets);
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

        [Test]
        public void Register_WithAReturnType_StoresItOnTheRegisteredParameterType()
        {
            StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object(), typeof(Widget));
            Assert.AreEqual(typeof(Widget), StepPatternCompiler.Registry.LookupByTypeName("widget").ParameterType);
        }

        [Test]
        public void Register_WithNoReturnType_DefaultsToObject()
        {
            StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
            Assert.AreEqual(typeof(object), StepPatternCompiler.Registry.LookupByTypeName("widget").ParameterType);
        }

        [Test]
        public void TryGetConverterForType_OneMatchInScope_ReturnsItsConverter()
        {
            StepPatternCompiler.Register("widget", "red|green|blue", raw => raw.ToUpperInvariant(), this, typeof(Widget));
            Assert.IsTrue(StepPatternCompiler.TryGetConverterForType(typeof(Widget), typeof(StepPatternCompilerTests).Assembly, out var converter));
            Assert.AreEqual("RED", converter("red"));
        }

        [Test]
        public void TryGetConverterForType_NoMatch_ReturnsFalse()
        {
            Assert.IsFalse(StepPatternCompiler.TryGetConverterForType(typeof(Gadget), typeof(StepPatternCompilerTests).Assembly, out _));
        }

        [Test]
        public void TryGetConverterForType_AMatchFromADifferentAssembly_IsIgnored()
        {
            // A source whose declaring type lives in the main Editor assembly, not this test assembly.
            var editorAssemblySource = typeof(StepPatternCompiler).GetMethod(nameof(StepPatternCompiler.Compile));
            StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, editorAssemblySource, typeof(Widget));

            Assert.IsFalse(StepPatternCompiler.TryGetConverterForType(typeof(Widget), typeof(StepPatternCompilerTests).Assembly, out _),
                "a converter registered from a different assembly must not satisfy a lookup scoped to this one");
        }

        [Test]
        public void TryGetConverterForType_TwoMatchesInTheSameScope_Throws()
        {
            StepPatternCompiler.Register("widget", "a", raw => raw, this, typeof(Widget));
            StepPatternCompiler.Register("widget-two", "b", raw => raw, this, typeof(Widget));

            Assert.Throws<PickleParameterTypeConflictException>(() =>
                StepPatternCompiler.TryGetConverterForType(typeof(Widget), typeof(StepPatternCompilerTests).Assembly, out _));
        }

        [Test]
        public void Register_ASourceDelegateWithNoDeclaringType_DoesNotThrow()
        {
            // MethodInfo.DeclaringType is documented to return null for a dynamic method with no owning type -
            // Register must not blindly dereference it when deriving the registration's source assembly.
            var method = new DynamicMethod("AnonymousConverter", typeof(object), new[] { typeof(string) });
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ret);
            var converter = (Func<string, object>)method.CreateDelegate(typeof(Func<string, object>));

            Assert.DoesNotThrow(() => StepPatternCompiler.Register("widget", "x", converter, converter, typeof(Widget)));
        }

#if UNITY_7000_0_OR_NEWER
        [Test]
        public void ClearCustomParameterTypesOnCodeReload_RemovesEveryCustomRegistration()
        {
            StepPatternCompiler.Register("widget", "red|green|blue", raw => raw, new object());
            var clear = typeof(StepPatternCompiler).GetMethod("ClearCustomParameterTypesOnCodeReload", BindingFlags.NonPublic | BindingFlags.Static);
            try
            {
                clear.Invoke(null, null);
                Assert.IsFalse(StepPatternCompiler.TryGetConverter("widget", out _));
            }
            finally
            {
                // The reload hook is a blanket ClearCustomTypes(): it also wipes out any other permanently
                // registered custom type that happens to already be registered when this test runs (e.g.
                // GherkinSuiteAttributeTests' "color", registered by the real production scan). Redo the same
                // generic "scan every non-ignored type in this assembly for [ParameterType] methods" pass
                // PickleFeatureRun.For itself does, so this test's pass/fail doesn't depend on run order
                // relative to whichever other test triggered that scan. Re-registering an already-correct type
                // (including "widget" itself, already un-registered above) is a no-op/non-issue either way.
                new ParameterTypeRegistry().ScanAssembly(typeof(StepPatternCompilerTests).Assembly,
                    t => !t.IsDefined(typeof(PickleIgnoreAttribute), inherit: false));
            }
        }
#endif
    }
}
