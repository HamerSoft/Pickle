using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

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
    }
}
