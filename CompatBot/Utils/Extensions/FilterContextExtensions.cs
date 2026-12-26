using System.Collections.Frozen;
using CompatBot.Database;

namespace CompatBot.Utils.Extensions;

internal static class FilterContextExtensions
{
    internal static readonly FilterContext[] ContextFlagValues = Enum.GetValues<FilterContext>();
    private static readonly FrozenDictionary<FilterContext, char> ContextFlagToChar = new Dictionary<FilterContext, char>
    {
        [FilterContext.Chat] = 'c',
        [FilterContext.Invite] = 'i',
        [FilterContext.Log] = 'l',
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<char, FilterContext> CharToContextFlag = new Dictionary<char, FilterContext>
    {
        ['c'] = FilterContext.Chat,
        ['i'] = FilterContext.Invite,
        ['l'] = FilterContext.Log,
    }.ToFrozenDictionary();
    
    public static string ToFlagsString(this FilterContext flags)
        => new(
            ContextFlagValues
                .Select(fa => flags.HasFlag(fa) ? ContextFlagToChar[fa] : '-')
                .ToArray()
        );

    public static FilterContext ToFilterContext(this string flags)
        => flags.ToCharArray()
            .Select(c => CharToContextFlag.TryGetValue(c, out var f)? f: 0)
            .Aggregate((a, b) => a | b);

    public static string GetLegend(string wrapChar = "`")
    {
        var result = new StringBuilder("Context flag legend:");
        foreach (FilterContext c in ContextFlagValues)
            result.Append($"\n{wrapChar}{ContextFlagToChar[c]}{wrapChar} = {c}");
        return result.ToString();
    }
}