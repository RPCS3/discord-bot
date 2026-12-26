using System.Collections.Frozen;
using CompatBot.Database;

namespace CompatBot.Commands.AutoCompleteProviders.EnumConverters;

public class FilterContextConverter: IEnumConverter<FilterContext, FilterContextConverter>
{
    public static FilterContext[] EnumFlagValues { get; } = Enum.GetValues<FilterContext>();

    public static FrozenDictionary<FilterContext, char> EnumFlagToChar { get; } = new Dictionary<FilterContext, char>
    {
        [FilterContext.Chat] = 'c',
        [FilterContext.Invite] = 'i',
        [FilterContext.Log] = 'l',
    }.ToFrozenDictionary();

    public static FrozenDictionary<char, FilterContext> CharToEnumFlag { get; } = new Dictionary<char, FilterContext>
    {
        ['c'] = FilterContext.Chat,
        ['i'] = FilterContext.Invite,
        ['l'] = FilterContext.Log,
    }.ToFrozenDictionary();
}