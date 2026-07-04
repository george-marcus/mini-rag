namespace MiniRag.Core.Common;

public enum ResultStatus
{
    Ok,
    BadRequest,
    Unauthorized,
    Forbidden,
    NotFound,
    Locked,
    TooManyRequests,
}

public sealed record Result(ResultStatus Status, object? Body)
{
    public static Result Ok(object? body) => new(ResultStatus.Ok, body);
    public static Result Fail(ResultStatus status, object? body) => new(status, body);
}
