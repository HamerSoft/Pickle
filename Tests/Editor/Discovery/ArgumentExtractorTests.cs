using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;
using UnityEngine;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    enum Hue { Red, Green, Blue }

    enum DoorState { Open, Closed, Locked }

    class CrateLine
    {
        public string Name { get; set; }
        public int Qty { get; set; }
    }

    class ArenaConfig
    {
        public int Rounds { get; set; }
    }

    class NoParameterlessCtor
    {
        public NoParameterlessCtor(int seed) { }
    }

    class QuotedFixtureSteps
    {
        [Given("the quoted-fixture name is {string}")] public void Name(string name) { }
        [Given("the quoted-fixture word is {word}")] public void Word(string word) { }
        [Given("the quoted-fixture speed is {float}")] public void Speed(double speed) { }
        [Given(@"^the quoted-fixture raw text is (.*)$")] public void Raw(string text) { }
        [Given("the quoted-fixture anything is {}")] public void Anything(object value) { }
        [Given("the quoted-fixture duration is {long}")] public void Duration(long duration) { }
        [Given("the quoted-fixture precision is {double}")] public void Precision(double precision) { }
        [Given("the quoted-fixture size is {byte}")] public void Size(byte size) { }
    }

    // [PickleIgnore]-marked so the real production scan (PickleFeatureRun.For, exercised elsewhere by
    // GherkinSuiteAttributeTests on this same test assembly) never picks this up - same convention as
    // GadgetParameterTypeSteps/BadlyShapedParameterTypeSteps in ParameterTypeRegistryTests.cs.
    [PickleIgnore]
    class ThrowingColorParameterTypeSteps
    {
        [ParameterType("throwing-color", @"red|green|blue")]
        private static object ParseThrowingColor(string value) => throw new FormatException("bad color");
    }

    public class ArgumentExtractorTests
    {
        // Nested so it does not collide with FakeSteps in StepRegistryTests.cs (same namespace).
        class FakeSteps
        {
            public void GivenGold(int amount) { }
            public void GivenTable(string name, PickleDataTable table) { }
            public void GivenRichDocString(string name, PickleDocString doc) { }
            public void GivenOneArg(int a) { }
            public void GivenDocString(string name, string docString) { }
            public void GivenNoArgs() { }
            public void GivenOptionalWord(string word) { }
            public void GivenHue(Hue hue) { }
            public void GivenHueAsLong(long value) { }
            public void GivenThrowingColor(object color) { }
            public void GivenDoorState(DoorState state) { }
            public void GivenOptionalAge(int? age) { }
            public void GivenTicketId(Guid id) { }
            public void GivenCrateList(string source, List<CrateLine> items) { }
            public void GivenArenaConfig(string name, ArenaConfig config) { }
            public void GivenNoCtorList(string source, List<NoParameterlessCtor> items) { }
            public void GivenScalarList(string source, List<int> numbers) { }
            public void GivenDictionaryConfig(string source, Dictionary<string, string> config) { }
            public void GivenVector3(Vector3 position) { }
            public void GivenColor(Color color) { }
            public void GivenLayerMask(LayerMask mask) { }
        }

        [SetUp]
        public void SetUp() => StepPatternCompiler.Register("hue", "red|green|blue", raw => Enum.Parse(typeof(Hue), raw, ignoreCase: true), this);

        [TearDown]
        public void TearDown()
        {
            StepPatternCompiler.Unregister("hue");
            StepPatternCompiler.Unregister("throwing-color");
        }

        static StepBinding MakeBinding(string pattern, string methodName)
        {
            return new StepBinding(new Regex(pattern), typeof(FakeSteps).GetMethod(methodName));
        }

        [Test]
        public void Extract_ConvertsCapturedGroupToParameterType()
        {
            var binding = MakeBinding(@"the player has (\d+) gold", nameof(FakeSteps.GivenGold));
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has 7 gold", null, null));
            Assert.AreEqual(7, args[0]);
        }

        [Test]
        public void Extract_AppendsDataTable_WhenStepHasOneAndMethodExpectsOne()
        {
            var binding = MakeBinding(@"a shop named (.*)", nameof(FakeSteps.GivenTable));
            var table = new PickleDataTable(new[] { new[] { "item", "price" } });
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a shop named Bob's", table, null));
            Assert.AreSame(table, args[1]);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_OnCountMismatch()
        {
            var binding = MakeBinding(@"the player has (\d+) gold and (\d+) silver", nameof(FakeSteps.GivenOneArg));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has 1 gold and 2 silver", null, null)));
        }

        [Test]
        public void Extract_AppendsDocString_WhenStepHasOneAndMethodExpectsString()
        {
            var binding = MakeBinding(@"a note named (.*)", nameof(FakeSteps.GivenDocString));
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a note named memo", null, "line one\nline two"));
            Assert.AreEqual("line two", ((string)args[1]).Split('\n')[1]);
        }

        [Test]
        public void Extract_AppendsPickleDocString_WhenStepHasOneAndMethodExpectsPickleDocString()
        {
            var binding = MakeBinding(@"a payload named (.*)", nameof(FakeSteps.GivenRichDocString));
            var args = ArgumentExtractor.Extract(binding,
                new PickleStep("Given", "a payload named cfg", null, "{\"a\":1}", "json"));
            var doc = (PickleDocString)args[1];
            Assert.AreEqual("{\"a\":1}", doc.Content);
            Assert.AreEqual("json", doc.MediaType);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_WhenMethodExpectsPickleDocStringButStepHasNone()
        {
            var binding = MakeBinding(@"a payload named (.*)", nameof(FakeSteps.GivenRichDocString));
            var ex = Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a payload named cfg", null, null)));
            StringAssert.Contains("the method expects a doc string but the step has none", ex.Message);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_WhenMethodExpectsTableButStepHasNone()
        {
            var binding = MakeBinding(@"a shop named (.*)", nameof(FakeSteps.GivenTable));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a shop named Bob's", null, null)));
        }

        [TestCase("the quoted-fixture name is \"Bob\"", "Bob")]
        [TestCase("the quoted-fixture name is 'Bob'", "Bob")]
        [TestCase("the quoted-fixture name is \"\"", "")]
        [TestCase("the quoted-fixture name is \"say \\\"hi\\\"\"", "say \"hi\"")]
        public void Extract_StringParameter_IsPassedWithoutItsQuotes(string stepText, string expected)
        {
            var args = ExtractViaRegistry(stepText);
            Assert.AreEqual(expected, args[0]);
        }

        [Test]
        public void Extract_WordParameter_IsPassedAsIs()
        {
            Assert.AreEqual("banana", ExtractViaRegistry("the quoted-fixture word is banana")[0]);
        }

        [Test]
        public void Extract_AnonymousParameter_PassesTheRawTextUnconverted()
        {
            Assert.AreEqual("42", ExtractViaRegistry("the quoted-fixture anything is 42")[0]);
        }

        [Test]
        public void Extract_FloatParameter_IsConvertedToDouble()
        {
            Assert.AreEqual(2.5d, ExtractViaRegistry("the quoted-fixture speed is 2.5")[0]);
        }

        [Test]
        public void Extract_LongParameter_IsConverted()
        {
            Assert.AreEqual(9000000000L, ExtractViaRegistry("the quoted-fixture duration is 9000000000")[0]);
        }

        [Test]
        public void Extract_DoubleParameter_IsConverted()
        {
            Assert.AreEqual(3.5d, ExtractViaRegistry("the quoted-fixture precision is 3.5")[0]);
        }

        [Test]
        public void Extract_ByteParameter_IsConverted()
        {
            Assert.AreEqual((byte)200, ExtractViaRegistry("the quoted-fixture size is 200")[0]);
        }

        [Test]
        public void Extract_RawRegexCapture_KeepsQuotesItMatched()
        {
            // Only a Cucumber {string} capture is unquoted; a raw regex capture is exactly what the regex matched.
            Assert.AreEqual("\"Bob\"", ExtractViaRegistry("the quoted-fixture raw text is \"Bob\"")[0]);
        }

        static object[] ExtractViaRegistry(string stepText)
        {
            var registry = new StepRegistry();
            registry.ScanAssembly(typeof(QuotedFixtureSteps).Assembly);
            var step = new PickleStep("Given", stepText, null, null);
            return ArgumentExtractor.Extract(registry.Match(stepText), step);
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_OnConversionFailure()
        {
            var binding = MakeBinding(@"the player has (.*) gold", nameof(FakeSteps.GivenGold));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player has lots gold", null, null)));
        }

        [Test]
        public void Extract_ThrowsPickleStepArgumentMismatchException_WhenAnOptionalRawRegexGroupDoesNotParticipate()
        {
            // The optional "(try )?" group never fires for this step text - it must not silently become "".
            var binding = MakeBinding(@"^I (try )?open the door$", nameof(FakeSteps.GivenOptionalWord));
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "I open the door", null, null)));
        }

        [Test]
        public void Extract_ACustomParameterType_UsesItsRegisteredConverter()
        {
            var binding = new StepBinding(new Regex(@"the light turns (red|green|blue)"),
                typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenHue)), new[] { "hue" });
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns red", null, null));
            Assert.AreEqual(Hue.Red, args[0]);
        }

        [Test]
        public void Extract_Vector3BuiltIn_ConvertsThroughTheRealCompiledPipeline()
        {
            var compiled = StepPatternCompiler.CompileStep("the player moves to {vector3}");
            var binding = new StepBinding(compiled.Regex, typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenVector3)), compiled.ParameterTypeNames);
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the player moves to (-1.5, 2, 0)", null, null));
            Assert.AreEqual(new Vector3(-1.5f, 2f, 0f), args[0]);
        }

        [Test]
        public void Extract_ColorBuiltIn_ConvertsThroughTheRealCompiledPipeline()
        {
            var compiled = StepPatternCompiler.CompileStep("the light turns {color}");
            var binding = new StepBinding(compiled.Regex, typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenColor)), compiled.ParameterTypeNames);
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns #FF0000", null, null));
            Assert.AreEqual(new Color(1f, 0f, 0f, 1f), args[0]);
        }

        [Test]
        public void Extract_LayerMaskBuiltIn_ConvertsThroughTheRealCompiledPipeline()
        {
            var compiled = StepPatternCompiler.CompileStep("the raycast hits layer {layermask}");
            var binding = new StepBinding(compiled.Regex, typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenLayerMask)), compiled.ParameterTypeNames);
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the raycast hits layer \"Default, UI\"", null, null));
            Assert.AreEqual(LayerMask.GetMask("Default", "UI"), ((LayerMask)args[0]).value);
        }

        [Test]
        public void Extract_LayerMaskBuiltIn_UnknownNameThrowsArgumentMismatch()
        {
            var compiled = StepPatternCompiler.CompileStep("the raycast hits layer {layermask}");
            var binding = new StepBinding(compiled.Regex, typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenLayerMask)), compiled.ParameterTypeNames);
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the raycast hits layer \"NotARealLayer\"", null, null)));
        }

        [Test]
        public void Extract_TwoUnityBuiltInsInOnePattern_CapturesExactlyTwoGroupsNotMoreFromInnerParens()
        {
            // Every tuple-shaped built-in's regex has inner capturing parens (one per component); the vendored
            // CucumberExpression compiler must rewrite those to non-capturing groups, or two placeholders in one
            // pattern would report far more than two captured values.
            var compiled = StepPatternCompiler.CompileStep("the player moves to {vector3} carrying {rect}");
            Assert.AreEqual(2, compiled.ParameterTypeNames.Count);
            var match = compiled.Regex.Match("the player moves to (1, 2, 3) carrying (0, 0, 100, 50)");
            Assert.IsTrue(match.Success);
            Assert.AreEqual(3, match.Groups.Count); // whole match + exactly 2 captures
            Assert.AreEqual("(1, 2, 3)", match.Groups[1].Value);
            Assert.AreEqual("(0, 0, 100, 50)", match.Groups[2].Value);
        }

        [Test]
        public void Extract_ACustomConverterResult_CoercesToAWiderNumericParameterType()
        {
            StepPatternCompiler.Unregister("hue");
            // "seven" -> int 7: Convert.ChangeType("seven", typeof(long)) would FAIL, but
            // Convert.ChangeType(7, typeof(long)) succeeds - this diverges the two code paths, proving the
            // fallback coerces the CONVERTER'S RESULT, not the raw capture (a (\d+) capture parsing "7" would
            // succeed either way and not actually distinguish them).
            StepPatternCompiler.Register("hue", "seven", raw => 7, this); // converter returns int
            var binding = new StepBinding(new Regex(@"the count is (seven)"),
                typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenHueAsLong)), new[] { "hue" }); // parameter is long
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the count is seven", null, null));
            Assert.AreEqual(7L, args[0]);
        }

        [Test]
        public void Extract_WhenAnAttributePathConverterThrows_TheMessageContainsTheConverterOwnReason()
        {
            // I-3: MethodInfo.Invoke wraps a converter's own exception in TargetInvocationException. The
            // attribute path (ParameterTypeRegistry.ScanMethod) must unwrap it before it escapes, so the real
            // reason threads through to this reported message (ADR 0012) instead of the generic reflection
            // wrapper message ("Exception has been thrown by the target of an invocation.").
            new ParameterTypeRegistry().ScanType(typeof(ThrowingColorParameterTypeSteps));
            var binding = new StepBinding(new Regex(@"the light turns (red|green|blue)"),
                typeof(FakeSteps).GetMethod(nameof(FakeSteps.GivenThrowingColor)), new[] { "throwing-color" });
            var ex = Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the light turns red", null, null)));
            StringAssert.Contains("bad color", ex.Message);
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

        [Test]
        public void Extract_EnumParameter_WithNoRegisteredConverter_IsCaseInsensitivelyConverted()
        {
            var binding = MakeBinding(@"^the door is (.*)$", nameof(FakeSteps.GivenDoorState));
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the door is open", null, null));
            Assert.AreEqual(DoorState.Open, args[0]);
        }

        [Test]
        public void Extract_EnumParameter_WithAnInvalidValue_ThrowsNamingTheValidValues()
        {
            var binding = MakeBinding(@"^the door is (.*)$", nameof(FakeSteps.GivenDoorState));
            var ex = Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "the door is jammed", null, null)));
            StringAssert.Contains("Open, Closed, Locked", ex.Message);
        }

        [Test]
        public void Extract_NullableIntParameter_WithNoRegisteredConverter_IsConverted()
        {
            var binding = MakeBinding(@"^the age is (\d+)$", nameof(FakeSteps.GivenOptionalAge));
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "the age is 42", null, null));
            Assert.AreEqual(42, args[0]);
        }

        [Test]
        public void Extract_GuidParameter_WithNoRegisteredConverter_IsConverted()
        {
            var binding = MakeBinding(@"^the ticket id is (.*)$", nameof(FakeSteps.GivenTicketId));
            var args = ArgumentExtractor.Extract(binding,
                new PickleStep("Given", "the ticket id is 3fa85f64-5717-4562-b3fc-2c963f66afa6", null, null));
            Assert.AreEqual(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6"), args[0]);
        }

        [Test]
        public void Extract_AListTrailingParameter_AutoBindsTheStepTableViaToList()
        {
            var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenCrateList));
            var table = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null));
            Assert.AreEqual("goods", args[0]);
            var items = (List<CrateLine>)args[1];
            Assert.AreEqual(1, items.Count);
            Assert.AreEqual("sword", items[0].Name);
        }

        [Test]
        public void Extract_AClassTrailingParameter_AutoBindsTheStepTableViaToObject()
        {
            var binding = MakeBinding(@"an arena named (.*)", nameof(FakeSteps.GivenArenaConfig));
            var table = new PickleDataTable(new[] { new[] { "rounds", "3" } });
            var args = ArgumentExtractor.Extract(binding, new PickleStep("Given", "an arena named Colosseum", table, null));
            Assert.AreEqual("Colosseum", args[0]);
            Assert.AreEqual(3, ((ArenaConfig)args[1]).Rounds);
        }

        [Test]
        public void Extract_AValueTypeTrailingParameter_WithATablePresent_StillThrowsTheCaptureCountMismatch()
        {
            // Regression guard: a bare value-type "trailing parameter" must never be treated as auto-bindable,
            // even with a table present. Zero captures + one int parameter is exactly the shape that reaches
            // the new IsAutoBindableTableType check (parameters.Length == captures.Count + 1); int isn't IsClass,
            // so it must fall through to today's existing capture-count mismatch, table or not.
            var binding = MakeBinding(@"^open the vault$", nameof(FakeSteps.GivenGold));
            var table = new PickleDataTable(new[] { new[] { "x" } });
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "open the vault", table, null)));
        }

        [Test]
        public void Extract_AnObjectTrailingParameter_WithATablePresent_StillThrowsTheCaptureCountMismatch()
        {
            // Regression guard: `object` is the anonymous-type shape (Task 4's `{}` parameter type, e.g.
            // GivenThrowingColor(object color) used elsewhere in this fixture) and must be explicitly excluded
            // from auto-binding in IsAutoBindableTableType - without that exclusion, `object` would otherwise
            // pass a naive "has a parameterless ctor" check. Zero captures + table present must still fall
            // through to today's existing capture-count mismatch, same as the int regression test above.
            var binding = MakeBinding(@"^open the vault with color$", nameof(FakeSteps.GivenThrowingColor));
            var table = new PickleDataTable(new[] { new[] { "x" } });
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "open the vault with color", table, null)));
        }

        [Test]
        public void Extract_AListTrailingParameter_WhoseElementHasNoParameterlessConstructor_ThrowsNamingTheElementType()
        {
            var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenNoCtorList));
            var table = new PickleDataTable(new[] { new[] { "seed" }, new[] { "1" } });
            var ex = Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null)));
            StringAssert.Contains(nameof(NoParameterlessCtor), ex.Message);
        }

        [Test]
        public void Extract_AListOfScalarsTrailingParameter_WithATablePresent_StillThrowsTheCaptureCountMismatch()
        {
            var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenScalarList));
            var table = new PickleDataTable(new[] { new[] { "1" }, new[] { "2" } });
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null)));
        }

        [Test]
        public void Extract_ADictionaryTrailingParameter_WithATablePresent_StillThrowsTheCaptureCountMismatch()
        {
            var binding = MakeBinding(@"a config named (.*)", nameof(FakeSteps.GivenDictionaryConfig));
            var table = new PickleDataTable(new[] { new[] { "key" }, new[] { "value" } });
            Assert.Throws<PickleStepArgumentMismatchException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a config named settings", table, null)));
        }

        [Test]
        public void Extract_AutoBoundTable_APickleDataTableConversionException_SurfacesUnwrapped()
        {
            var binding = MakeBinding(@"a crate of (.*)", nameof(FakeSteps.GivenCrateList));
            // header/data row cell-count mismatch -> DataTableConverter.ToList throws PickleDataTableConversionException
            var table = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword" } });
            Assert.Throws<PickleDataTableConversionException>(() =>
                ArgumentExtractor.Extract(binding, new PickleStep("Given", "a crate of goods", table, null)));
        }
    }
}
