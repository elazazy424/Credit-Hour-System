namespace CHS.DAL.Entities
{
    /// <summary>One change to a tracked entity, written automatically on SaveChanges.</summary>
    public class AuditEntry
    {
        public long Id { get; set; }
        public string EntityName { get; set; } = string.Empty;
        public string EntityKey { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;

        /// <summary>JSON object: { "Property": { "Old": ..., "New": ... } }.</summary>
        public string Changes { get; set; } = "{}";

        public string? UserId { get; set; }
        public string? UserName { get; set; }

        /// <summary>Why the change was made (required for grade changes after publishing).</summary>
        public string? Reason { get; set; }

        public DateTimeOffset Timestamp { get; set; }
    }

    public class Notification
    {
        public long Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? ReadAt { get; set; }
    }

    /// <summary>Refresh token for the local login. Only a hash of the token is stored.</summary>
    public class RefreshToken
    {
        public long Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string TokenHash { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? RevokedAt { get; set; }
        public string? ReplacedByHash { get; set; }
        public string? CreatedByIp { get; set; }

        public bool IsActive(DateTimeOffset now) => RevokedAt == null && ExpiresAt > now;
    }

    /// <summary>
    /// Integration event waiting to be delivered to webhooks (LMS, finance, ...).
    /// Written in the same transaction as the change it describes (transactional outbox).
    /// </summary>
    public class OutboxMessage
    {
        public long Id { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Payload { get; set; } = "{}";
        public DateTimeOffset OccurredAt { get; set; }
        public DateTimeOffset? ProcessedAt { get; set; }
        public int Attempts { get; set; }
        public string? LastError { get; set; }
    }

    /// <summary>One API request, read by the Power BI report through /odata/Logs.</summary>
    public class RequestLog
    {
        public long Id { get; set; }
        public string? Message { get; set; }
        public string? MessageTemplate { get; set; }
        public string? Level { get; set; }
        public DateTimeOffset TimeStamp { get; set; }
        public string? Exception { get; set; }
        public string? Properties { get; set; }
        public string? LogEvent { get; set; }
        public string? RequestPath { get; set; }
        public string? RequestBody { get; set; }
        public string? ResponseBody { get; set; }
        public string? UserId { get; set; }
        public string? ClientIp { get; set; }
        public int? ElapsedMilliseconds { get; set; }
    }
}
