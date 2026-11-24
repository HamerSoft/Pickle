using System.Collections.Generic;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Parsing;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    class StockRow
    {
        public string Name { get; set; }
        public int Qty { get; set; }
    }

    class ReadOnlyStock
    {
        public string Name { get; }
        public int Qty { get; }
        public ReadOnlyStock(string name, int qty) { Name = name; Qty = qty; }
    }

    class FlagRow
    {
        public bool Active { get; set; }
    }

    public class DataTableAssertTests
    {
        [Test]
        public void AssertEquals_IdenticalTables_DoesNotThrow()
        {
            var table = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            Assert.DoesNotThrow(() => table.AssertEquals(new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } })));
        }

        [Test]
        public void AssertEquals_AChangedCell_ThrowsWithAMinusActualPlusExpectedPair()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "2" } });
            var actual = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("- | sword | 1 |", ex.Message);
            StringAssert.Contains("+ | sword | 2 |", ex.Message);
        }

        [Test]
        public void AssertEquals_AMissingRowInActual_ThrowsWithAPlusPrefixedRow()
        {
            var expected = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" }, new[] { "potion" } });
            var actual = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" } });
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("+ | potion |", ex.Message);
        }

        [Test]
        public void AssertEquals_AnExtraRowInActual_ThrowsWithAMinusPrefixedRow()
        {
            var expected = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" } });
            var actual = new PickleDataTable(new[] { new[] { "name" }, new[] { "sword" }, new[] { "potion" } });
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("- | potion |", ex.Message);
        }

        [Test]
        public void AssertEqualsGeneric_ActualSequenceMatchingTheExpectedTable_DoesNotThrow()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            var actual = new List<StockRow> { new StockRow { Name = "sword", Qty = 1 } };
            Assert.DoesNotThrow(() => expected.AssertEquals(actual));
        }

        [Test]
        public void AssertEqualsGeneric_ActualSequenceWithADifferentValue_ThrowsWithDiff()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "2" } });
            var actual = new List<StockRow> { new StockRow { Name = "sword", Qty = 1 } };
            var ex = Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
            StringAssert.Contains("- | sword | 1 |", ex.Message);
            StringAssert.Contains("+ | sword | 2 |", ex.Message);
        }

        [Test]
        public void AssertEqualsGeneric_AGetOnlyProperty_IsComparedCorrectly()
        {
            var expected = new PickleDataTable(new[] { new[] { "name", "qty" }, new[] { "sword", "1" } });
            var actual = new List<ReadOnlyStock> { new ReadOnlyStock("sword", 1) };
            Assert.DoesNotThrow(() => expected.AssertEquals(actual));
        }

        [Test]
        public void AssertEqualsGeneric_ABoolCellWithDifferentCasing_IsTreatedAsEqual()
        {
            var expected = new PickleDataTable(new[] { new[] { "active" }, new[] { "true" } });
            var actual = new List<FlagRow> { new FlagRow { Active = true } };
            Assert.DoesNotThrow(() => expected.AssertEquals(actual));
        }

        [Test]
        public void AssertEqualsGeneric_ABoolCellThatGenuinelyDiffers_StillThrows()
        {
            var expected = new PickleDataTable(new[] { new[] { "active" }, new[] { "true" } });
            var actual = new List<FlagRow> { new FlagRow { Active = false } };
            Assert.Throws<PickleDataTableAssertionException>(() => expected.AssertEquals(actual));
        }
    }
}
