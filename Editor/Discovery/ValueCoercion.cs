using System;
using System.Globalization;
using System.Linq;

namespace HamerSoft.Pickle.Editor.Discovery
{
    internal static class ValueCoercion
    {
        public static object ChangeType(string raw, Type target)
        {
            var underlying = Nullable.GetUnderlyingType(target);
            if (underlying != null)
                return string.IsNullOrEmpty(raw) ? null : ChangeType(raw, underlying);

            if (target.IsEnum)
                return ParseEnum(raw, target);

            if (target == typeof(Guid))
                return Guid.Parse(raw);

            return Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);
        }

        private static object ParseEnum(string raw, Type enumType)
        {
            var names = Enum.GetNames(enumType);
            var match = names.FirstOrDefault(name => string.Equals(name, raw, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                throw new FormatException(
                    $"'{raw}' is not a valid value for enum {enumType.Name}. Valid values: {string.Join(", ", names)}");
            }

            return Enum.Parse(enumType, match);
        }
    }
}
