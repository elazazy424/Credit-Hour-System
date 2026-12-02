namespace CHS.BLL.Common
{
    public enum OperationStatus
    {
        Success,
        NotFound,
        Conflict,
        Invalid,
        Forbidden
    }

    /// <summary>
    /// Outcome of a business operation. Controllers map <see cref="Status"/> to an HTTP status code
    /// so failures are no longer returned as 200 OK with an error string.
    /// </summary>
    public sealed record OperationResult(OperationStatus Status, string Message)
    {
        public bool Succeeded => Status == OperationStatus.Success;

        public static OperationResult Ok(string message) => new(OperationStatus.Success, message);
        public static OperationResult NotFound(string message) => new(OperationStatus.NotFound, message);
        public static OperationResult Conflict(string message) => new(OperationStatus.Conflict, message);
        public static OperationResult Invalid(string message) => new(OperationStatus.Invalid, message);
        public static OperationResult Forbidden(string message) => new(OperationStatus.Forbidden, message);
    }
}
