using System.IO;
using System.IO.Compression;
using System.IO.Pipelines;

namespace CompatBot.EventHandlers.LogParsing.ArchiveHandlers;

internal sealed class GzipHandler: IArchiveHandler
{
    private static readonly byte[] Header = [0x1F, 0x8B, 0x08];

    private bool isTarGz;
    
    public static readonly GzipHandler Instance = new();

    public long LogSize { get; private set; }
    public long SourcePosition { get; private set; }

    public Result<Error> CanHandle(string fileName, int fileSize, ReadOnlySpan<byte> header)
    {
        isTarGz = fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
        if (header.Length >= Header.Length)
        {
            if (header[..Header.Length].SequenceEqual(Header))
                return Result.Ok();
        }
        else if (fileName.EndsWith(".log.gz", StringComparison.OrdinalIgnoreCase)
                 && !fileName.Contains("tty.log", StringComparison.OrdinalIgnoreCase))
            return Result.Ok();
        return Result.Err<Error>();
    }

    public async Task FillPipeAsync(Stream sourceStream, PipeWriter writer, CancellationToken cancellationToken)
    {
        await using var statsStream = new BufferCopyStream(sourceStream);
        await using var gzipStream = new GZipStream(statsStream, CompressionMode.Decompress);
        if (isTarGz)
        {
            await TarHandler.Instance.FillPipeAsync(gzipStream, writer, cancellationToken).ConfigureAwait(false);
            return;
        }
        
        try
        {
            int read;
            FlushResult flushed;
            do
            {
                var memory = writer.GetMemory(Config.MinimumBufferSize);
                read = await gzipStream.ReadAsync(memory, cancellationToken);
                if (read > 0)
                    writer.Advance(read);
                SourcePosition = statsStream.Position;
                flushed = await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            } while (read > 0 && !(flushed.IsCompleted || flushed.IsCanceled || cancellationToken.IsCancellationRequested));

            var buf = statsStream.GetBufferedBytes();
            if (buf.Length > 3)
                LogSize = BitConverter.ToInt32(buf.AsSpan(buf.Length - 4, 4));
        }
        catch (Exception e)
        {
            Config.Log.Error(e, "Error filling the log pipe");
            await writer.CompleteAsync(e);
            return;
        }
        await writer.CompleteAsync();
    }
}