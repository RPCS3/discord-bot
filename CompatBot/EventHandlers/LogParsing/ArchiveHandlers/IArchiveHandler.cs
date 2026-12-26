using System.IO;
using System.IO.Pipelines;

namespace CompatBot.EventHandlers.LogParsing.ArchiveHandlers;

public interface IArchiveHandler
{
    Result<Error> CanHandle(string fileName, int fileSize, ReadOnlySpan<byte> header);
    Task FillPipeAsync(Stream sourceStream, PipeWriter writer, CancellationToken cancellationToken);
    long LogSize { get; }
    long SourcePosition { get; }
}

public readonly struct Error(string? message = null, string? code = null)
{
    public readonly string? Message = message;
    public readonly string? Code = code;
}