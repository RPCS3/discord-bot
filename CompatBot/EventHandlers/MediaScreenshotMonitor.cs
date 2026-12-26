using System.Threading.Channels;
using CompatApiClient.Utils;
using CompatBot.Commands;
using CompatBot.Database;
using CompatBot.Database.Providers;
using CompatBot.Ocr;
using CompatBot.Utils.Extensions;
using Microsoft.Extensions.Caching.Memory;

namespace CompatBot.EventHandlers;

internal sealed class MediaScreenshotMonitor
{
    private static readonly Channel<OcrTask> WorkQueue = Channel.CreateUnboundedPrioritized<OcrTask>(new(){ Comparer = new OcrTaskComparer() });
    private static readonly MemoryCache RemovedMessages = new(new MemoryCacheOptions() { ExpirationScanFrequency = TimeSpan.FromMinutes(10) });
    private static readonly TimeSpan MessageCachedTime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SignatureCachedTime = TimeSpan.FromMinutes(10);
    public DiscordClient Client { get; internal set; } = null!;
    public static int MaxQueueLength { get; private set; }

    public Task OnMessageCreated(DiscordClient client, MessageCreatedEventArgs evt)
        => OnMessage(client, evt.Message);

    public Task OnMessageUpdated(DiscordClient client, MessageUpdatedEventArgs evt)
        => OnMessage(client, evt.Message);

    private async Task OnMessage(DiscordClient client, DiscordMessage message)
    {
        if (!OcrProvider.IsAvailable)
            return;

        if (message.Author.IsBotSafeCheck())
            return;

#if !DEBUG
        if (await message.Author.IsSmartlistedAsync(client).ConfigureAwait(false))
            return;
#endif

        EnqueueOcrTask(message);
    }

    
    public static void EnqueueOcrTask(DiscordMessage message)
    {
        if (message is { Attachments: [], Embeds: [] })
            return;

        var images = Vision.GetImageAttachments(message)
            .Concat(Vision.GetImagesFromEmbeds(message))
            .ToList();
        var sig = GetSignatureLoose(message);
        var priority = 0;
        for (var r = 0; r < 4; r++)
            foreach (var url in images)
            {
                if (!WorkQueue.Writer.TryWrite(new(priority, r, message, sig, url)))
                    Config.Log.Warn($"Failed to create a new text recognition task for message {message.JumpLink} / {url}");
                priority++;
            }
    }

    public async Task ProcessWorkQueue()
    {
        if (!OcrProvider.IsAvailable)
            return;

        do
        {
            MaxQueueLength = Math.Max(MaxQueueLength, WorkQueue.Reader.Count);
            var ocrTask = await WorkQueue.Reader.ReadAsync(Config.Cts.Token).ConfigureAwait(false);
            if (Config.Cts.IsCancellationRequested)
                return;

            var (msg, signature, imgUrl) = (ocrTask.Message, ocrTask.Signature, ocrTask.ImageUrl);
            if (RemovedMessages.TryGetValue(msg.Id, out bool removed) && removed)
                continue;

            if (Uri.TryCreate(imgUrl, UriKind.Absolute, out var uri)
                && uri.Host.ToLowerOrdinal() is { Length: > 0 } host
                && (host is "klipy.com" || host.EndsWith(".klipy.com")))
            {
                continue;
            }

            try
            {
                var prefix = $"[{msg.Id % 100:00}]";
                if (RemovedMessages.TryGetValue(signature, out (Piracystring hit, DiscordMessage msg) previousItem))
                {
                    Config.Log.Debug($"{prefix} OCR result of message {msg.JumpLink} from user {msg.Author?.Username} ({msg.Author?.Id}):");
                    var ocrTextBuf = new StringBuilder($"OCR result of message <{msg.JumpLink}>:").AppendLine();
                    FilterAction suppressFlags = 0;
                    if ("media".Equals(msg.Channel?.Name))
                    {
                        suppressFlags = FilterAction.SendMessage | FilterAction.ShowExplain;
                    }
                    await ContentFilter.PerformFilterActions(
                        Client,
                        msg,
                        previousItem.hit,
                        suppressFlags,
                        $"Matched to previously removed message from {previousItem.msg.Author?.Mention}: {previousItem.msg.JumpLink}",
                        "🖼 Screenshot of an undesirable content",
                        "Screenshot of an undesirable content",
                        quoteTriggerContext: false
                    ).ConfigureAwait(false);
                    if (previousItem.hit.Actions.HasFlag(FilterAction.RemoveContent))
                        RemovedMessages.Set(msg.Id, true, MessageCachedTime);
                }
                else if (await OcrProvider.GetTextAsync(imgUrl, ocrTask.Rotation, Config.Cts.Token).ConfigureAwait(false) is ({Length: >0} result, var confidence))
                {
                    var cnt = true;
                    var duplicates = new HashSet<string>();
                    Config.Log.Debug($"""
                        {prefix} OCR result of message {msg.JumpLink} from user {msg.Author?.Username} ({msg.Author?.Id}) ({confidence * 100:0.00}/{Config.OcrMinAcceptedConfidence * 100:0.00}%):
                        {result}
                        """
                    );
                    var ocrTextBuf = new StringBuilder($"OCR result of message <{msg.JumpLink}> ({confidence * 100:0.00}%):").AppendLine()
                        .AppendLine(result.Sanitize());
                    if (cnt
                        && confidence > Config.OcrMinAcceptedConfidence
                        && await ContentFilter.FindTriggerAsync(FilterContext.Chat, result).ConfigureAwait(false) is Piracystring hit
                        && duplicates.Add(hit.String))
                    {
                        FilterAction suppressFlags = 0;
                        if ("media".Equals(msg.Channel?.Name))
                        {
                            suppressFlags = FilterAction.SendMessage | FilterAction.ShowExplain;
                        }
                        await ContentFilter.PerformFilterActions(
                            Client,
                            msg,
                            hit,
                            suppressFlags,
                            result,
                            "🖼 Screenshot of an undesirable content",
                            "Screenshot of an undesirable content"
                        ).ConfigureAwait(false);
                        if (hit.Actions.HasFlag(FilterAction.RemoveContent))
                        {
                            RemovedMessages.Set(msg.Id, true, MessageCachedTime);
                            if (signature is { Length: >0})
                                RemovedMessages.Set(signature, (hit, msg), SignatureCachedTime);
                        }
                        cnt &= !hit.Actions.HasFlag(FilterAction.RemoveContent) && !hit.Actions.HasFlag(FilterAction.IssueWarning);
                    }
                    var ocrText = ocrTextBuf.ToString();
                    var hasVkDiagInfo = ocrText.Contains("Vulkan Diagnostics Tool v")
                                        || ocrText.Contains("VkDiag Version:");
                    if (!cnt || hasVkDiagInfo)
                    {
                        try
                        {
                            var botSpamCh = await Client.GetChannelAsync(Config.ThumbnailSpamId).ConfigureAwait(false);
                            await botSpamCh.SendAutosplitMessageAsync(ocrTextBuf, blockStart: "", blockEnd: "").ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            Config.Log.Warn(ex);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Config.Log.Warn(e);
            }
        } while (!Config.Cts.IsCancellationRequested);
    }

    private static string GetSignaturePrecise(DiscordMessage msg)
    {
        var result = msg.Content ?? "";
        foreach (var att in msg.Attachments)
            result += $"📎 {att.FileName} ({att.FileSize})\n";
        return result.TrimEnd();
    }

    private static string GetSignatureLoose(DiscordMessage msg)
    {
        var result = msg.Content ?? "";
        foreach (var att in msg.Attachments.OrderByDescending(a => a.FileSize))
            result += $"📎 ({att.FileSize})\n";
        return result.TrimEnd();
    }

    private record OcrTask(int Priority, int Rotation, DiscordMessage Message, string Signature, string ImageUrl);

    private class OcrTaskComparer : IComparer<OcrTask>
    {
        public int Compare(OcrTask? x, OcrTask? y) => Comparer<int?>.Default.Compare(x?.Priority, y?.Priority);
    }
}