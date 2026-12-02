namespace CHS.BLL.Common
{
    public enum ResultStatus
    {
        Success,
        Created,
        NotFound,
        Conflict,
        Invalid,
        Forbidden
    }

    /// <summary>Outcome of a business operation without a value. Controllers map the status to an HTTP code.</summary>
    public record Result(ResultStatus Status, string? Message = null)
    {
        public bool Succeeded => Status is ResultStatus.Success or ResultStatus.Created;

        public static Result Ok(string? message = null) => new(ResultStatus.Success, message);
        public static Result NotFound(string message) => new(ResultStatus.NotFound, message);
        public static Result Conflict(string message) => new(ResultStatus.Conflict, message);
        public static Result Invalid(string message) => new(ResultStatus.Invalid, message);
        public static Result Forbidden(string message) => new(ResultStatus.Forbidden, message);
    }

    /// <summary>Outcome of a business operation that returns a value on success.</summary>
    public sealed record Result<T>(ResultStatus Status, T? Value = default, string? Message = null)
    {
        public bool Succeeded => Status is ResultStatus.Success or ResultStatus.Created;

        public static Result<T> Ok(T value, string? message = null) => new(ResultStatus.Success, value, message);
        public static Result<T> Created(T value) => new(ResultStatus.Created, value);
        public static Result<T> NotFound(string message) => new(ResultStatus.NotFound, default, message);
        public static Result<T> Conflict(string message) => new(ResultStatus.Conflict, default, message);
        public static Result<T> Invalid(string message) => new(ResultStatus.Invalid, default, message);
        public static Result<T> Forbidden(string message) => new(ResultStatus.Forbidden, default, message);

        public static implicit operator Result<T>(Result failure) => new(failure.Status, default, failure.Message);
    }
}
