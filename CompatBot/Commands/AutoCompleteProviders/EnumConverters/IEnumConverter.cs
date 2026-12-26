using System.Collections.Frozen;

namespace CompatBot.Commands.AutoCompleteProviders.EnumConverters;

public interface IEnumConverter<TEnum, TValueProvider>: IEnumValuesProvider<TEnum>
    where TEnum : struct, Enum
    where TValueProvider: IEnumValuesProvider<TEnum>
{
    public static virtual string ToFlagsString(TEnum value)
        => new(
            TValueProvider.EnumFlagValues
                .Select(
                    fa => value.HasFlag(fa)
                        ? TValueProvider.EnumFlagToChar[fa]
                        : '-'
                ).ToArray()
        );

    public static virtual TEnum ToEnum(string value)
    {
        var flagsValue = value.ToCharArray()
            .Select(
                c => TValueProvider.CharToEnumFlag.TryGetValue(c, out var f)
                    ? f
                    : default
            ).Select(e => Convert.ToInt32(e))
            .Aggregate((a, b) => a | b);
        return (TEnum)Enum.ToObject(typeof(TEnum), flagsValue);
    }
}

public interface IEnumValuesProvider<T>
    where T: struct, Enum
{
    static abstract T[] EnumFlagValues { get; }
    static abstract FrozenDictionary<T, char> EnumFlagToChar { get; }
    static abstract FrozenDictionary<char, T> CharToEnumFlag { get; }
}