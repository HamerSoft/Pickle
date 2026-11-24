using System;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    enum Season { Spring, Summer, Autumn, Winter }

    public class ValueCoercionTests
    {
        [Test]
        public void ChangeType_EnumValue_IsCaseInsensitive()
        {
            Assert.AreEqual(Season.Summer, ValueCoercion.ChangeType("SUMMER", typeof(Season)));
        }

        [Test]
        public void ChangeType_EnumValue_NoMatch_ThrowsFormatExceptionNamingValidValues()
        {
            var ex = Assert.Throws<FormatException>(() => ValueCoercion.ChangeType("Blizzard", typeof(Season)));
            StringAssert.Contains("Blizzard", ex.Message);
            StringAssert.Contains("Spring, Summer, Autumn, Winter", ex.Message);
        }

        [Test]
        public void ChangeType_NullableInt_NonEmptyValue_ConvertsToTheUnderlyingType()
        {
            Assert.AreEqual(42, ValueCoercion.ChangeType("42", typeof(int?)));
        }

        [Test]
        public void ChangeType_NullableInt_EmptyValue_ReturnsNull()
        {
            Assert.IsNull(ValueCoercion.ChangeType("", typeof(int?)));
        }

        [Test]
        public void ChangeType_NullableEnum_UsesEnumParsing()
        {
            Assert.AreEqual(Season.Winter, ValueCoercion.ChangeType("winter", typeof(Season?)));
        }

        [Test]
        public void ChangeType_Guid_ParsesTheValue()
        {
            Assert.AreEqual(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6"),
                ValueCoercion.ChangeType("3fa85f64-5717-4562-b3fc-2c963f66afa6", typeof(Guid)));
        }

        [Test]
        public void ChangeType_Guid_InvalidValue_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => ValueCoercion.ChangeType("not-a-guid", typeof(Guid)));
        }

        [Test]
        public void ChangeType_AnUnrelatedType_FallsBackToConvertChangeType()
        {
            Assert.AreEqual(42, ValueCoercion.ChangeType("42", typeof(int)));
        }
    }
}
