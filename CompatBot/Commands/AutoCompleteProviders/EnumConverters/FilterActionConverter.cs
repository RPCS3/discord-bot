using System.Collections.Frozen;
using CompatBot.Database;

namespace CompatBot.Commands.AutoCompleteProviders.EnumConverters;

public class FilterActionConverter: IEnumConverter<FilterAction, FilterActionConverter>
{
    public static FilterAction[] EnumFlagValues { get; } = Enum.GetValues<FilterAction>();

    public static FrozenDictionary<FilterAction, char> EnumFlagToChar { get; } = new Dictionary<FilterAction, char>
    {
        [FilterAction.RemoveContent] = 'r',
        [FilterAction.IssueWarning] = 'w',
        [FilterAction.SendMessage] = 'm',
        [FilterAction.ShowExplain] = 'e',
        [FilterAction.MuteModQueue] = 'u',
        [FilterAction.Kick] = 'k',
    }.ToFrozenDictionary();

    public static FrozenDictionary<char, FilterAction> CharToEnumFlag { get; } = new Dictionary<char, FilterAction>
    {
        ['r'] = FilterAction.RemoveContent,
        ['w'] = FilterAction.IssueWarning,
        ['m'] = FilterAction.SendMessage,
        ['e'] = FilterAction.ShowExplain,
        ['u'] = FilterAction.MuteModQueue,
        ['k'] = FilterAction.Kick,
    }.ToFrozenDictionary();
}