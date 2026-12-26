namespace CompatBot.Utils;

public record Err;
public record Err<T>(T Error): Err;
public record Ok;
public record Ok<T>(T Value): Ok;

public union Result<E>(Ok, Err<E>);
public union Result<T, E>(Ok<T>, Err<E>);
public static class Result
{
    public static Ok Ok() => new();
    public static Ok<T> Ok<T>(T value) => new(value);
    public static Err Err() => new();
    public static Err<E> Err<E>() where E: struct => new(default);
    public static Err<E> Err<E>(E error) => new(error);
}

public readonly struct Error(string? message = null, string? code = null)
{
    public readonly string? Message = message;
    public readonly string? Code = code;
}

public record None;
public record Some<T>(T Value);
public union Option<T>(None, Some<T>);
public static class Option
{
    public static Some<T> Some<T>(T value) => new(value);
}