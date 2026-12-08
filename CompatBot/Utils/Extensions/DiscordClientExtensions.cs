using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using CompatApiClient.Utils;
using CompatBot.EventHandlers;
using DSharpPlus.Commands.Processors.TextCommands;
using DSharpPlus.Exceptions;

namespace CompatBot.Utils;

public static class DiscordClientExtensions
{
    private static readonly ConcurrentDictionary<ulong, DiscordRole> ResolvedRoles = new();

    public static async ValueTask<DiscordMember?> GetMemberAsync(
        this DiscordClient client,
        ulong? guildId,
        ulong userId,
        [CallerFilePath]string? callerPath = null,
        [CallerMemberName]string? callerName = null,
        [CallerLineNumber]int? callerLine = null)
    {
        try
        {
            var query = client.Guilds.AsEnumerable();
            if (guildId.HasValue)
                query = query.Where(g => g.Key == guildId.Value);
            var guildList = query.ToList();
            var result = guildList.SelectMany(g => g.Value.Members.Values).FirstOrDefault(m => m.Id == userId);
            if (result is not null)
                return result;

            var fetchTasks = guildList.Select(async g => await g.Value.GetMemberAsync(userId)).ToList();
            foreach (var task in fetchTasks)
            {
                result = await task.ConfigureAwait(false);
                if (result is not null)
                    return result;
            }
        }
        catch (NotFoundException)
        {
            Config.Log.Warn($"Failed to fetch member data ({callerName} in {callerPath}:{callerLine})");
        }
        catch (Exception e)
        {
            Config.Log.Warn(e, $"Failed to fetch member data ({callerName} in {callerPath}:{callerLine})");
        }
        return null;
    }

    public static ValueTask<DiscordMember?> GetMemberAsync(this DiscordClient client, ulong userId) => GetMemberAsync(client, (ulong?)null, userId);
    public static ValueTask<DiscordMember?> GetMemberAsync(this DiscordClient client, DiscordUser user) => GetMemberAsync(client, user.Id);
    public static ValueTask<DiscordMember?> GetMemberAsync(this DiscordClient client, ulong guildId, DiscordUser user) => GetMemberAsync(client, guildId, user.Id);
    public static ValueTask<DiscordMember?> GetMemberAsync(this DiscordClient client, DiscordGuild? guild, DiscordUser user) => GetMemberAsync(client, guild, user.Id);
    public static ValueTask<DiscordMember?> GetMemberAsync(this DiscordClient client, DiscordGuild? guild, ulong userId)
        => guild is null ? GetMemberAsync(client, userId) : GetMemberAsync(client, guild.Id, userId);

    public static ValueTask<string> GetUserNameAsync(this CommandContext ctx, ulong userId, bool? forDmPurposes = null, string defaultName = "Unknown user")
        => GetUserNameAsync(ctx.Client, ctx.Channel, userId, forDmPurposes, defaultName);
    
    public static async ValueTask<string> GetUserNameAsync(this DiscordClient client, DiscordChannel channel, ulong userId, bool? forDmPurposes = null, string defaultName = "Unknown user")
    {
        var isPrivate = forDmPurposes ?? channel.IsPrivate;
        if (userId is 0)
            return "";

        try
        {
            return (await client.GetUserAsync(userId)).Username;
        }
        catch (NotFoundException)
        {
            return isPrivate ? $"@{userId}" : defaultName;
        }
    }

    public static async ValueTask RemoveReactionAsync(this DiscordMessage message, DiscordEmoji emoji)
    {
        try
        {
            await message.DeleteOwnReactionAsync(emoji).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Config.Log.Warn(e);
        }
    }

    public static async ValueTask ReactWithAsync(this DiscordMessage message, DiscordEmoji emoji, string? fallbackMessage = null, bool? showBoth = null)
    {
        try
        {
            var isDm = message.Channel?.IsPrivate ?? true;
            showBoth ??= isDm;
            var canReact = isDm;
            if (!canReact && message.Channel?.Guild.CurrentMember is {} botMember)
            {
                var botPerms = await message.Channel.GetPermissionsForMemberAsync(botMember).ConfigureAwait(false);
                canReact = botPerms.HasPermission(DiscordPermission.AddReactions);
            }
            if (canReact)
                await message.CreateReactionAsync(emoji).ConfigureAwait(false);
            if ((!canReact || showBoth.Value) && !string.IsNullOrEmpty(fallbackMessage) && message.Channel is not null)
                await message.Channel.SendMessageAsync(fallbackMessage).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Config.Log.Warn(e);
        }
    }

    public static ValueTask RemoveReactionAsync(this TextCommandContext ctx, DiscordEmoji emoji) => RemoveReactionAsync(ctx.Message, emoji);

    public static ValueTask ReactWithAsync(this TextCommandContext ctx, DiscordEmoji emoji, string? fallbackMessage = null, bool? showBoth = null)
        => ReactWithAsync(ctx.Message, emoji, fallbackMessage, showBoth ?? (ctx.Prefix == Config.AutoRemoveCommandPrefix));

    public static async Task<IReadOnlyCollection<DiscordMessage>> GetMessagesBeforeAsync(this DiscordChannel channel, ulong beforeMessageId, int limit = 100, DateTime? timeLimit = null)
    {
        if (timeLimit > DateTime.UtcNow)
            throw new ArgumentException("Time limit can't be set in the future", nameof(timeLimit));

        var afterTime = timeLimit ?? DateTime.UtcNow.AddSeconds(-30);
        var messages = await channel.GetMessagesBeforeCachedAsync(beforeMessageId, limit).ConfigureAwait(false);
        return messages.TakeWhile(m => m.CreationTimestamp > afterTime).ToList().AsReadOnly();
    }

    public static async ValueTask<DiscordMessage?> ReportAsync(
        this DiscordClient client,
        string infraction,
        DiscordMessage message,
        string trigger,
        string? matchedOn,
        int? filterId,
        string? context,
        ReportSeverity severity,
        bool truncateContent,
        string? actionList = null,
        DateTime? timestamp = null,
        bool quoteContext = true)
    {
        var logChannel = await client.GetChannelAsync(Config.BotLogId).ConfigureAwait(false);
        var embedBuilder = await MakeReportTemplateAsync(
            client,
            infraction,
            filterId,
            message,
            severity,
            truncateContent,
            actionList,
            timestamp
        ).ConfigureAwait(false);
        var reportText = trigger is {Length: >0} ? $"Triggered by: `{matchedOn?.Trim(40) ?? trigger}`\n" : "";
        if (context is {Length: >0})
        {
            var mod = "";
            if (truncateContent)
            {
                var truncatedCtx = Truncate(context, trigger, matchedOn).Trim();
                if (truncatedCtx is {Length: >0})
                {
                    context = truncatedCtx;
                    mod = " (truncated)";
                }
            }
            if (quoteContext)
                reportText += $"Triggered in{mod}:\n```{context.Sanitize()}```\n";
            else
                reportText += $"Triggered in{mod}: {context}\n";
        }
        embedBuilder.Description = reportText + embedBuilder.Description;
        return await logChannel.SendMessageAsync(new DiscordMessageBuilder().AddEmbed(embedBuilder.Build())).ConfigureAwait(false);
    }

    public static async ValueTask<DiscordMessage> ReportAsync(
        this DiscordClient client,
        string infraction,
        DiscordMessage message,
        IEnumerable<DiscordMember?> reporters,
        string? comment,
        ReportSeverity severity,
        bool truncateContent)
    {
        var getLogChannelTask = client.GetChannelAsync(Config.BotLogId);
        var embedBuilder = await MakeReportTemplateAsync(client, infraction, null, message, severity, truncateContent).ConfigureAwait(false);
        var reportText = string.IsNullOrEmpty(comment) ? "" : comment.Sanitize() + Environment.NewLine;
        embedBuilder.Description = (reportText + embedBuilder.Description).Trim(EmbedPager.MaxDescriptionLength);
        var mentions = reporters.Where(m => m is not null).Select(GetMentionWithNickname!);
        embedBuilder.AddField("Reporters", string.Join(Environment.NewLine, mentions));
        var logChannel = await getLogChannelTask.ConfigureAwait(false);
        return await logChannel.SendMessageAsync(
            new DiscordMessageBuilder()
                .AddEmbed(embedBuilder.Build())
        ).ConfigureAwait(false);
    }

    public static async ValueTask<DiscordMessage> ReportAsync(this DiscordClient client, string infraction, string description, ICollection<DiscordMember>? potentialVictims, ReportSeverity severity)
    {
        var result = new DiscordEmbedBuilder
        {
            Title = infraction,
            Color = GetColor(severity),
            Description = description.Trim(EmbedPager.MaxDescriptionLength),
        };
        if (potentialVictims?.Count > 0)
            result.AddField("Potential Targets", string.Join(Environment.NewLine, potentialVictims.Select(GetMentionWithNickname)).Trim(EmbedPager.MaxFieldLength));
        var logChannel = await client.GetChannelAsync(Config.BotLogId).ConfigureAwait(false);
        return await logChannel.SendMessageAsync(
            new DiscordMessageBuilder()
                .AddEmbed(result.Build())
        ).ConfigureAwait(false);
    }

    public static string GetMentionWithNickname(this DiscordMember member)
        => member.DisplayName == member.Username
            ? $"<@{member.Id}> (`{member.Username.Sanitize()}#{member.Discriminator}`)"
            : $"<@{member.Id}> (`{member.Username.Sanitize()}#{member.Discriminator}`, shown as `{member.DisplayName.Sanitize()}`)";

    public static async ValueTask<string> GetUsernameWithNicknameAsync(this DiscordUser user, DiscordClient client, DiscordGuild? guild = null)
        => (await client.GetMemberAsync(guild, user).ConfigureAwait(false)).GetUsernameWithNickname()
           ?? $"`{user.Username.Sanitize()}#{user.Discriminator}`";

    public static string? GetUsernameWithNickname(this DiscordMember? member)
        => member is null
            ? null
            : member.DisplayName == member.Username
                ? $"`{member.Username.Sanitize()}#{member.Discriminator}`"
                : $"`{member.Username.Sanitize()}#{member.Discriminator}` (shown as `{member.DisplayName.Sanitize()}`)";

    [return: NotNullIfNotNull(nameof(fallbackEmoji))]
    public static DiscordEmoji? GetEmoji(this DiscordClient client, string? emojiName, string? fallbackEmoji = null)
        => GetEmoji(client, emojiName, fallbackEmoji == null ? null : DiscordEmoji.FromUnicode(fallbackEmoji));

    [return: NotNullIfNotNull(nameof(fallbackEmoji))]
    public static DiscordEmoji? GetEmoji(this DiscordClient client, string? emojiName, DiscordEmoji? fallbackEmoji)
    {
        if (string.IsNullOrEmpty(emojiName))
            return fallbackEmoji;

        if (DiscordEmoji.TryFromName(client, emojiName, true, out var result))
            return result;
        
        if (DiscordEmoji.TryFromName(client, $":{emojiName}:", true, out result))
            return result;
        
        if (DiscordEmoji.TryFromUnicode(emojiName, out result))
            return result;
        return fallbackEmoji;
    }

    public static Task SendMessageAsync(this DiscordChannel channel, string message, byte[]? attachment, string? filename)
    {
        if (!string.IsNullOrEmpty(filename) && attachment?.Length > 0)
            return channel.SendMessageAsync(new DiscordMessageBuilder().AddFile(filename, new MemoryStream(attachment)).WithContent(message));
        return channel.SendMessageAsync(message);
    }

    public static async ValueTask<DiscordRole?> FindRoleAsync(this DiscordClient client, DiscordGuild? guild, ulong roleId)
    {
        if (roleId is 0)
            return null;

        if (ResolvedRoles.TryGetValue(roleId, out var result))
            return result;

        try
        {
            if (guild is not null)
                return await guild.GetRoleAsync(roleId).ConfigureAwait(false);

            foreach (var g in client.Guilds.Values)
            {
                var guildRoles = await g.GetRolesAsync().ConfigureAwait(false);
                if (guildRoles.FirstOrDefault(r => r.Id == roleId) is DiscordRole role)
                {
                    ResolvedRoles[roleId] = role;
                    return role;
                }
            }
        }
        catch (Exception e)
        {
            Config.Log.Error(e, $"Failed to resolve role {roleId}");
        }
        return null;
    }

    private static async ValueTask<DiscordEmbedBuilder> MakeReportTemplateAsync(
        DiscordClient client,
        string infraction,
        int? filterId,
        DiscordMessage message,
        ReportSeverity severity,
        bool truncateContent,
        string? actionList = null,
        DateTime? timestamp = null)
    {
        var content = message.Content;
        if (message.Channel.IsPrivate)
            severity = ReportSeverity.None;
        var needsAttention = severity > ReportSeverity.Low;
        if (message.Embeds is {Count: >0})
        {
            if (content is {Length: >0})
                content += Environment.NewLine;

            var srcEmbed = message.Embeds[0];
            content += $"🔤 {srcEmbed.Title}";
            if (srcEmbed.Fields is {Count: >0})
                content += $"{Environment.NewLine}{srcEmbed.Description}{Environment.NewLine}+{srcEmbed.Fields.Count} fields";
        }
        if (message.Attachments is {Count: >0})
        {
            if (content is {Length: >0})
                content += Environment.NewLine;
            content += string.Join(Environment.NewLine, message.Attachments.Select(a => $"📎 {a.FileName} ({a.FileSize})"));
        }

        if (content is not {Length: >0})
            content = "🤔 something fishy is going on here, there was no message or attachment";
        DiscordMember? author = null;
        try
        {
            author = await client.GetMemberAsync(message.Author).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Config.Log.Warn(e, $"Failed to get the member info for user {message.Author.Id} ({message.Author.Username})");
        }
        var result = new DiscordEmbedBuilder
            {
                Title = infraction,
                Color = GetColor(severity),
            }.AddField("Violator", author is null ? message.Author.Mention : author.GetMentionWithNickname(), true)
            .AddField("Channel", message.Channel.IsPrivate ? "Bot's DM" : message.JumpLink.ToString(), true);
        if (filterId is not null)
            result.AddField("Filter #", filterId.ToString()!, true);
        result.AddField("Content of the offending item", content.Trim(EmbedPager.MaxFieldLength));
        if (actionList is { Length: >0})
            result.AddField("Filter Actions", actionList, true);
        if (timestamp is not null)
            result.AddField("Post to action lag", (timestamp.Value - message.Timestamp).AsShortTimespan(), true);
        if (needsAttention && !message.Channel.IsPrivate)
            result.AddField("Link to the message", message.JumpLink.ToString(), true);
#if DEBUG
        result.WithFooter("Test bot instance");
#endif
        return result;
    }

    private static DiscordColor GetColor(ReportSeverity severity)
        => severity switch
        {
            ReportSeverity.Low => Config.Colors.LogInfo,
            ReportSeverity.Medium => Config.Colors.LogNotice,
            ReportSeverity.High => Config.Colors.LogAlert,
            _ => Config.Colors.LogUnknown
        };

    private static string Truncate(string content)
    {
        var lines = content.Split('\n', 4).Take(3); // take the first three lines
        return string.Join('\n', lines);
    }
    
    private static string Truncate(string content, string trigger, string? matchedOn)
    {
        if (trigger is not {Length: >0} && matchedOn is not {Length: >0})
            return Truncate(content);

        try
        {
            /*
            var idx = content.IndexOf(trigger);
            var start = Math.Max(0, idx - 100);
            var end = Math.Min(content.Length - 1, idx + 100);
            var result = content[start..end];
            */

            matchedOn = matchedOn?.Split('\n').FirstOrDefault(l => l is {Length: >0})
                ?? trigger;
            var minLen = trigger.Length;
            if (minLen is 0 || matchedOn.Length < minLen)
                minLen = matchedOn.Length;
            var lines = content.Split('\n');
            var idx = lines.Index()
                .FirstOrDefault(
                    i =>
                        i.Item.Length >= minLen
                        && (i.Item.Contains(trigger, StringComparison.OrdinalIgnoreCase)
                            || i.Item.Contains(matchedOn))
                ).Index;
            var start = Math.Max(0, idx - 1);
            var end = Math.Min(lines.Length - 1, idx + 1);
            return string.Join('\n', lines[start..end]);
        }
        catch (Exception e)
        {
            Config.Log.Warn(e, $"Failed to truncate content lines for trigger '{trigger}' in '{content}'");
            return Truncate(content);
        }
    }
}