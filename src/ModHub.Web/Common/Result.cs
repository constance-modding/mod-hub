namespace ModHub.Web.Common;

public enum ServiceError
{
    None,
    Unauthenticated,
    Forbidden,
    Banned,
    AccountTooNew,
    NotFound,
    Invalid,
    Conflict,
    RateLimited,
}

public class Result
{
    protected Result(ServiceError error, string? message)
    {
        Error = error;
        Message = message;
    }

    public ServiceError Error { get; }
    public string? Message { get; }
    public bool IsSuccess => Error == ServiceError.None;

    public static Result Ok() => new(ServiceError.None, null);

    public static Result Fail(ServiceError error, string? message = null) => new(error, message ?? error.ToString());
}

public sealed class Result<T> : Result
{
    private Result(T? value, ServiceError error, string? message) : base(error, message)
    {
        Value = value;
    }

    public T? Value { get; }

    public static Result<T> Ok(T value) => new(value, ServiceError.None, null);

    public new static Result<T> Fail(ServiceError error, string? message = null) => new(default, error, message ?? error.ToString());

    public static Result<T> From(Result failure) => new(default, failure.Error, failure.Message);
}
