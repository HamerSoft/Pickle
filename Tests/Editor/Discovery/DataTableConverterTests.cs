using System;
using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;
using UnityEngine;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class InventoryItem
    {
        public string Name { get; set; }
        public int Qty { get; set; }
    }

    class ItemWithOverride
    {
        [TableColumn("qty")] public int Amount { get; set; }
    }

    class Settings
    {
        public int Volume { get; set; }
        public string Difficulty { get; set; }
    }

    struct StructItem
    {
        public string Name { get; set; }
        public int Qty { get; set; }
    }

    struct StructSettings
    {
        public int Volume { get; set; }
    }

    class ItemWithIndexer
    {
        public string Name { get; set; }
        public int this[int i] { get => 0; set { } }
    }

    public class DataTableConverterTests
    {
        [Test]
        public void ToList_AMultiRowTable_ReturnsOneTPerDataRow()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword", "1" },
                new[] { "shield", "2" },
            });

            var items = table.ToList<InventoryItem>();

            Assert.AreEqual(2, items.Count);
            Assert.AreEqual("sword", items[0].Name);
            Assert.AreEqual(1, items[0].Qty);
            Assert.AreEqual("shield", items[1].Name);
            Assert.AreEqual(2, items[1].Qty);
        }

        [TestCase("Qty")]
        [TestCase("QTY")]
        [TestCase("q_t_y")]
        [TestCase("q t y")]
        public void ToList_HeaderMatching_IsCaseAndSeparatorInsensitive(string header)
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", header },
                new[] { "sword", "1" },
            });

            Assert.AreEqual(1, table.ToList<InventoryItem>()[0].Qty);
        }

        [Test]
        public void ToList_AnExtraUnmatchedHeader_IsIgnored()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty", "notes" },
                new[] { "sword", "1", "sharp" },
            });

            Assert.AreEqual("sword", table.ToList<InventoryItem>()[0].Name);
        }

        [Test]
        public void ToList_APropertyWithNoMatchingHeader_IsLeftAtItsDefault()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name" },
                new[] { "sword" },
            });

            Assert.AreEqual(0, table.ToList<InventoryItem>()[0].Qty);
        }

        [Test]
        public void ToList_ATableColumnOverride_MatchesAHeaderTheOwnPropertyNameWouldNotMatch()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "qty" },
                new[] { "5" },
            });

            Assert.AreEqual(5, table.ToList<ItemWithOverride>()[0].Amount);
        }

        [Test]
        public void ToList_ATableColumnOverride_WithNoMatchingHeaderAtAll_IsLeftAtItsDefault()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name" },
                new[] { "sword" },
            });

            Assert.AreEqual(0, table.ToList<ItemWithOverride>()[0].Amount);
        }

        [Test]
        public void ToList_ATableColumnOverride_ReplacesThePropertysOwnNameRatherThanAddingToIt()
        {
            // [TableColumn("qty")] on Amount means "amount" no longer matches it - only "qty" does.
            var table = new PickleDataTable(new[]
            {
                new[] { "amount" },
                new[] { "5" },
            });

            Assert.AreEqual(0, table.ToList<ItemWithOverride>()[0].Amount);
        }

        [Test]
        public void ToList_OnlyAHeaderRow_ReturnsAnEmptyList()
        {
            var table = new PickleDataTable(new[] { new[] { "name", "qty" } });
            Assert.IsEmpty(table.ToList<InventoryItem>());
        }

        [Test]
        public void ToList_ARowWithFewerCellsThanTheHeader_ThrowsNamingTheRow()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword" }, // missing the "qty" cell
            });

            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<InventoryItem>());
            StringAssert.Contains("row 1", ex.Message.ToLowerInvariant());
        }

        [Test]
        public void ToList_ACellThatCannotConvert_ThrowsNamingTheRowColumnAndValue()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword", "not-a-number" },
            });

            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<InventoryItem>());
            StringAssert.Contains("not-a-number", ex.Message);
            StringAssert.Contains("Qty", ex.Message);
        }

        [Test]
        public void ToObject_ATwoColumnTable_PopulatesOneInstance()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "volume", "80" },
                new[] { "difficulty", "hard" },
            });

            var settings = table.ToObject<Settings>();

            Assert.AreEqual(80, settings.Volume);
            Assert.AreEqual("hard", settings.Difficulty);
        }

        [Test]
        public void ToObject_AnUnrecognizedKey_IsIgnored()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "volume", "80" },
                new[] { "unknown-key", "x" },
            });

            Assert.AreEqual(80, table.ToObject<Settings>().Volume);
        }

        [TestCase(1)]
        [TestCase(3)]
        public void ToObject_ATableWithoutExactlyTwoColumns_Throws(int columnCount)
        {
            var row = new string[columnCount];
            for (var i = 0; i < columnCount; i++) row[i] = $"c{i}";
            var table = new PickleDataTable(new[] { row });

            Assert.Throws<PickleDataTableConversionException>(() => table.ToObject<Settings>());
        }

        [Test]
        public void ToObject_AnEmptyTable_Throws()
        {
            var table = new PickleDataTable(new string[0][]);
            Assert.Throws<PickleDataTableConversionException>(() => table.ToObject<Settings>());
        }

        [Test]
        public void ToList_AStructT_AssignsCellsToTheReturnedStruct()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "qty" },
                new[] { "sword", "1" },
            });

            var items = table.ToList<StructItem>();

            Assert.AreEqual("sword", items[0].Name);
            Assert.AreEqual(1, items[0].Qty);
        }

        [Test]
        public void ToObject_AStructT_AssignsCellsToTheReturnedStruct()
        {
            var table = new PickleDataTable(new[] { new[] { "volume", "80" } });

            Assert.AreEqual(80, table.ToObject<StructSettings>().Volume);
        }

        [Test]
        public void ToList_AHeaderMatchingAnIndexerName_IsIgnoredRatherThanCrashing()
        {
            var table = new PickleDataTable(new[]
            {
                new[] { "name", "item" },
                new[] { "sword", "5" },
            });

            Assert.AreEqual("sword", table.ToList<ItemWithIndexer>()[0].Name);
        }
    }

    enum Shade { Crimson, Jade }

    class ShadedItem
    {
        public Shade Color { get; set; }
    }

    class PlacedItem
    {
        public Vector3 Position { get; set; }
    }

    public class DataTableConverterCustomConverterTests
    {
        [TearDown]
        public void TearDown()
        {
            StepPatternCompiler.Unregister("shade");
            StepPatternCompiler.Unregister("shade-two");
        }

        [Test]
        public void ToList_APropertyType_UsesARegisteredCustomConverterFromTsOwnAssembly()
        {
            StepPatternCompiler.Register("shade", "crimson|jade", raw => Enum.Parse(typeof(Shade), raw, ignoreCase: true), this, typeof(Shade));

            var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });

            Assert.AreEqual(Shade.Crimson, table.ToList<ShadedItem>()[0].Color);
        }

        [Test]
        public void ToList_APropertyType_UsesAUnityBuiltInParameterTypeConverter()
        {
            // Vector3 is a true built-in (ADR 0037), not a _custom registration - a table column bound to it
            // must use the same converter a {vector3} step argument does, not fall back to Convert.ChangeType.
            var table = new PickleDataTable(new[] { new[] { "position" }, new[] { "(1, 2, 3)" } });

            Assert.AreEqual(new Vector3(1, 2, 3), table.ToList<PlacedItem>()[0].Position);
        }

        [Test]
        public void ToList_NoRegisteredConverterForThePropertyType_FallsBackToTheBuiltInEnumSupport()
        {
            // Control case: no custom converter is registered for Shade here, so the built-in enum fallback
            // (ValueCoercion) must convert the cell.
            var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });
            Assert.AreEqual(Shade.Crimson, table.ToList<ShadedItem>()[0].Color);
        }

        [Test]
        public void ToList_TwoCustomConvertersInTsOwnAssemblyReturningTheSameType_ThrowsNamingTheConflict()
        {
            StepPatternCompiler.Register("shade", "crimson|jade", raw => Enum.Parse(typeof(Shade), raw, ignoreCase: true), this, typeof(Shade));
            StepPatternCompiler.Register("shade-two", "crimson|jade", raw => Enum.Parse(typeof(Shade), raw, ignoreCase: true), this, typeof(Shade));

            var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });

            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<ShadedItem>());
            StringAssert.Contains("shade", ex.Message);
            StringAssert.Contains("shade-two", ex.Message);
            StringAssert.Contains("crimson", ex.Message, "the conflict message should carry the raw cell value, like every other conversion-failure message does");
        }

        [Test]
        public void ToList_ARegisteredConverterThatThrows_WrapsItInPickleDataTableConversionException()
        {
            StepPatternCompiler.Register("shade", "crimson|jade", raw => throw new ArgumentException("not a real shade"), this, typeof(Shade));

            var table = new PickleDataTable(new[] { new[] { "color" }, new[] { "crimson" } });

            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<ShadedItem>());
            StringAssert.Contains("not a real shade", ex.Message);
        }
    }

    enum CrateHue { Ruby, Sapphire }

    class CrateLabel
    {
        public CrateHue Hue { get; set; }
    }

    class StockLine
    {
        public int? Count { get; set; }
    }

    class AssetRow
    {
        public Guid Id { get; set; }
    }

    public class DataTableConverterBuiltInConversionTests
    {
        [Test]
        public void ToList_EnumColumn_WithNoRegisteredConverter_IsCaseInsensitivelyConverted()
        {
            var table = new PickleDataTable(new[] { new[] { "hue" }, new[] { "ruby" } });
            Assert.AreEqual(CrateHue.Ruby, table.ToList<CrateLabel>()[0].Hue);
        }

        [Test]
        public void ToList_NullableIntColumn_AnEmptyCell_ResultsInNull()
        {
            var table = new PickleDataTable(new[] { new[] { "count" }, new[] { "" } });
            Assert.IsNull(table.ToList<StockLine>()[0].Count);
        }

        [Test]
        public void ToList_GuidColumn_IsConverted()
        {
            var table = new PickleDataTable(new[] { new[] { "id" }, new[] { "3fa85f64-5717-4562-b3fc-2c963f66afa6" } });
            Assert.AreEqual(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6"), table.ToList<AssetRow>()[0].Id);
        }

        [Test]
        public void ToList_AnInvalidEnumCell_ThrowsPickleDataTableConversionExceptionNamingTheRowAndColumn()
        {
            var table = new PickleDataTable(new[] { new[] { "hue" }, new[] { "ultraviolet" } });
            var ex = Assert.Throws<PickleDataTableConversionException>(() => table.ToList<CrateLabel>());
            StringAssert.Contains("row 1", ex.Message.ToLowerInvariant());
            StringAssert.Contains("hue", ex.Message.ToLowerInvariant());
        }
    }
}
