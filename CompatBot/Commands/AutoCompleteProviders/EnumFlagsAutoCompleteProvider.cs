using CompatBot.Commands.AutoCompleteProviders.EnumConverters;
using CompatBot.Database;

namespace CompatBot.Commands.AutoCompleteProviders;

public abstract class EnumFlagsAutoCompleteProvider<TEnum, TConverter>: IAutoCompleteProvider
    where TEnum: struct, Enum
    where TConverter: IEnumConverter<TEnum, TConverter>
{
    static EnumFlagsAutoCompleteProvider()
    {
        var validValues = TConverter.EnumFlagValues;
        MinValue = ToInt(validValues[0]);
        MaxValue = validValues.Select(ToInt).Aggregate((a, b) => a | b);
        ChoiceList = new DiscordAutoCompleteChoice[MaxValue+1];
        ChoiceList[0] = new("Default", 0);
        ChoiceList[MaxValue] = new("All", MaxValue);
        for (var i = MinValue; i < MaxValue; i++)
            ChoiceList[i] = new($"{TConverter.ToFlagsString(FromInt(i))}: {FromInt(i).ToString()}", i);
    }

    private static readonly int MinValue;
    private static readonly int MaxValue;
    private static readonly DiscordAutoCompleteChoice[] ChoiceList;
    
    public ValueTask<IEnumerable<DiscordAutoCompleteChoice>> AutoCompleteAsync(AutoCompleteContext context)
        => ValueTask.FromResult(GetChoices(Parse(context.UserInput)));

    private static int Parse(string? input)
    {
        if (input is not {Length: >0})
            return 0;
        return ToInt(TConverter.ToEnum(input));
    }

    private static IEnumerable<DiscordAutoCompleteChoice> GetChoices(int start)
    {
        List<DiscordAutoCompleteChoice> result = [ChoiceList[start]];
        for (var i = MinValue; i <= MaxValue; i <<= 1)
        {
            var nextVal = start | i;
            if (nextVal != start)
                result.Add(ChoiceList[nextVal]);
        }
        return result.Take(25);
    }

    private static int ToInt(TEnum value) => Convert.ToInt32(value);
    private static TEnum FromInt(int value) => (TEnum)Enum.ToObject(typeof(TEnum), value);
}

public class FilterContextAutoCompleteProvider: EnumFlagsAutoCompleteProvider<FilterContext, FilterContextConverter>;
public class FilterActionAutoCompleteProvider: EnumFlagsAutoCompleteProvider<FilterAction, FilterActionConverter>;