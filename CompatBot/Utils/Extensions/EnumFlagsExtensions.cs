using CompatBot.Commands.AutoCompleteProviders.EnumConverters;
using CompatBot.Database;

namespace CompatBot.Utils.Extensions;

internal static class EnumFlagsExtensions
{
    public static string ToFlagsString<TEnum, TConverter>(TEnum value)
        where TEnum : struct, Enum
        where TConverter : IEnumConverter<TEnum, TConverter>
        => TConverter.ToFlagsString(value);
    
    public static string ToFlagsString(this FilterAction value)
        => ToFlagsString<FilterAction, FilterActionConverter>(value);
    
    public static string ToFlagsString(this FilterContext value)
        => ToFlagsString<FilterContext, FilterContextConverter>(value);

    public static string GetLegend<TEnum, TConverter>(string flagsType)
        where TEnum : struct, Enum
        where TConverter : IEnumConverter<TEnum, TConverter>
    {
        var result = new StringBuilder($"{flagsType} flags legend:");
        foreach (var c in TConverter.EnumFlagValues)
            result.Append($"\n{TConverter.EnumFlagToChar[c]} = {c}");
        return result.ToString();
    }
}