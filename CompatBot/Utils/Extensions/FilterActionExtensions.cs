using System.Collections.Frozen;
using CompatBot.Database;

namespace CompatBot.Utils.Extensions;

internal static class FilterActionExtensions
{
    internal static readonly FilterAction[] ActionFlagValues = Enum.GetValues<FilterAction>();
    private static readonly FrozenDictionary<FilterAction, char> ActionFlagToChar = new Dictionary<FilterAction, char>
    {
        [FilterAction.RemoveContent] = 'r',
        [FilterAction.IssueWarning] = 'w',
        [FilterAction.SendMessage] = 'm',
        [FilterAction.ShowExplain] = 'e',
        [FilterAction.MuteModQueue] = 'u',
        [FilterAction.Kick] = 'k',
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<char, FilterAction> CharToActionFlag = new Dictionary<char, FilterAction>
    {
        ['r'] = FilterAction.RemoveContent,
        ['w'] = FilterAction.IssueWarning,
        ['m'] = FilterAction.SendMessage,
        ['e'] = FilterAction.ShowExplain,
        ['u'] = FilterAction.MuteModQueue,
        ['k'] = FilterAction.Kick,
    }.ToFrozenDictionary();
    
    public static string ToFlagsString(this FilterAction flags)
        => new(
            ActionFlagValues
                .Select(fa => flags.HasFlag(fa) ? ActionFlagToChar[fa] : '-')
                .ToArray()
        );

    public static FilterAction ToFilterAction(this string flags)
        => flags.ToCharArray()
            .Select(c => CharToActionFlag.TryGetValue(c, out var f)? f: 0)
            .Aggregate((a, b) => a | b);

    public static string GetLegend(string wrapChar = "`")
    {
        var result = new StringBuilder("Actions flag legend:");
        foreach (FilterAction fa in ActionFlagValues)
            result.Append($"\n{wrapChar}{ActionFlagToChar[fa]}{wrapChar} = {fa}");
        return result.ToString();
    }
}