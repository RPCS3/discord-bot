using CompatBot.Database;
using CompatBot.Database.Providers;
using CompatBot.Utils.Extensions;

namespace CompatBot.EventHandlers;

internal static class ContentFilterMonitor
{
    public static async Task<bool> OnMessageCreated(DiscordClient c, MessageCreatedEventArgs args)
    {
        if (!args.Author.IsBotSafeCheck()
            && args.Message is
            {
                Reference: null,
                ReferencedMessage: null,
                Content: "."
            } msg)
        {
            await ContentFilter.PerformFilterActions(
                c,
                args.Message,
                new()
                {
                    Id = -2,
                    String = msg.Content,
                    Context = FilterContext.Chat,
                    Actions = FilterAction.RemoveContent | FilterAction.MuteModQueue | FilterAction.Kick,
                },
                infraction: "🤖 User bot",
                triggerContext: "Spam bot message pattern"
            ).ConfigureAwait(false);
            return false;
        }
        
        return await ContentFilter.IsClean(c, args.Message).ConfigureAwait(false);
    }

    public static async Task<bool> OnMessageUpdated(DiscordClient c, MessageUpdatedEventArgs args)
    {
        if (args is { MessageBefore: {} previous, Message: var current }
            && (
                current.Attachments.Count > previous.Attachments.Count
                || current.Attachments.Count == previous.Attachments.Count
                    && !current.Attachments.Select(a => a.FileSize).SequenceEqual(previous.Attachments.Select(a => a.FileSize))
            ) && !args.Author.IsBotSafeCheck())
        {
            Config.Log.Debug($"""
                User bot adding attachments, previous message content:
                {args.MessageBefore?.Content}
                """
            );
            await ContentFilter.PerformFilterActions(
                c,
                args.Message,
                new()
                {
                    Id = -3,
                    String = "message attachments",
                    Context = FilterContext.Chat,
                    Actions = FilterAction.RemoveContent | FilterAction.MuteModQueue | FilterAction.Kick,
                },
                infraction: "🤖 User bot",
                triggerContext: $"""
                    Modifying message attachments as a regular user, previous message content:
                    {args.MessageBefore?.Content}
                    """
            ).ConfigureAwait(false);
            return false;
        }
        
        return await ContentFilter.IsClean(c, args.Message).ConfigureAwait(false);
    }

    public static async Task OnReaction(DiscordClient c, MessageReactionAddedEventArgs e)
    {
        try
        {
            if (e.User.IsBotSafeCheck())
                return;

            var emoji = c.GetEmoji(":piratethink:", Config.Reactions.PiracyCheck);
            if (e.Emoji != emoji)
                return;

            var message = e.Message;
            if (message.Author is null)
                message = await e.Channel.GetMessageAsync(e.Message.Id).ConfigureAwait(false);
            if (message.Attachments.Any() || message.Embeds.Any())
                MediaScreenshotMonitor.EnqueueOcrTask(message);
            if (await ContentFilter.IsClean(c, message, true).ConfigureAwait(false))
                await DiscordInviteFilter.CheckMessageInvitesAreSafeAsync(c, message).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Config.Log.Warn(ex, $"Failed to check message {e.Message.JumpLink} from {e.Message.Author}");
        }
    }
}