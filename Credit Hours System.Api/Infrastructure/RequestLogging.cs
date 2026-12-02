using CHS.DAL;
using CHS.DAL.Entities;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace CHS.Api.Infrastructure
{
    /// <summary>Removes secrets and personal identifiers from request/response bodies before they are logged.</summary>
    public static class SensitiveDataRedactor
    {
        public const string Mask = "***";
        public const int MaxLoggedBodyLength = 4000;

        private static readonly string[] SensitiveKeyParts =
        {
            "password", "token", "secret", "apikey", "api_key", "authorization", "nationalid", "dateofbirth", "phone"
        };

        /// <summary>Body with sensitive JSON values masked; non-JSON bodies are not logged; long bodies are cut.</summary>
        public static string? Redact(string? body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return body;

            JsonNode? node;
            try
            {
                node = JsonNode.Parse(body);
            }
            catch (JsonException)
            {
                return "[non-JSON body not logged]";
            }

            if (node is null)
                return body;

            RedactNode(node);
            var redacted = node.ToJsonString();
            return redacted.Length > MaxLoggedBodyLength ? redacted[..MaxLoggedBodyLength] + "...[truncated]" : redacted;
        }

        public static bool IsSensitiveKey(string key)
        {
            var normalized = key.Replace("-", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
            return SensitiveKeyParts.Any(part => normalized.Contains(part.Replace("_", string.Empty)));
        }

        private static void RedactNode(JsonNode node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (var key in obj.Select(p => p.Key).ToList())
                    {
                        if (IsSensitiveKey(key))
                            obj[key] = Mask;
                        else if (obj[key] is JsonNode child)
                            RedactNode(child);
                    }
                    break;
                case JsonArray array:
                    foreach (var item in array)
                        if (item != null)
                            RedactNode(item);
                    break;
            }
        }
    }

    /// <summary>
    /// In-memory queue between the request pipeline and the database writer, so logging never slows a request.
    /// When the writer falls behind, the oldest entries are dropped instead of using unbounded memory.
    /// </summary>
    public sealed class RequestLogQueue
    {
        private readonly Channel<RequestLog> channel = Channel.CreateBounded<RequestLog>(
            new BoundedChannelOptions(5000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

        public bool TryWrite(RequestLog log) => channel.Writer.TryWrite(log);
        public ChannelReader<RequestLog> Reader => channel.Reader;
    }

    /// <summary>Records every /api request (method, path, status, time, user, redacted bodies) for the Power BI report.</summary>
    public sealed class RequestLoggingMiddleware
    {
        private const int MaxCapturedBytes = 64 * 1024;
        private readonly RequestDelegate next;
        private readonly RequestLogQueue queue;

        public RequestLoggingMiddleware(RequestDelegate next, RequestLogQueue queue)
        {
            this.next = next;
            this.queue = queue;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                await next(context);
                return;
            }

            var stopwatch = Stopwatch.StartNew();
            string? requestBody = null;
            if (IsJson(context.Request.ContentType) && context.Request.ContentLength is > 0 and <= MaxCapturedBytes)
            {
                context.Request.EnableBuffering();
                using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
                requestBody = await reader.ReadToEndAsync(context.RequestAborted);
                context.Request.Body.Position = 0;
            }

            var originalBody = context.Response.Body;
            await using var buffer = new MemoryStream();
            context.Response.Body = buffer;
            Exception? failure = null;
            try
            {
                await next(context);
            }
            catch (Exception ex)
            {
                failure = ex;
                throw;
            }
            finally
            {
                stopwatch.Stop();
                buffer.Position = 0;
                string? responseBody = null;
                if (IsJson(context.Response.ContentType) && buffer.Length <= MaxCapturedBytes)
                    responseBody = Encoding.UTF8.GetString(buffer.ToArray());
                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody);
                context.Response.Body = originalBody;

                var status = failure != null ? 500 : context.Response.StatusCode;
                queue.TryWrite(new RequestLog
                {
                    TimeStamp = DateTimeOffset.UtcNow,
                    Level = status >= 500 ? "Error" : status >= 400 ? "Warning" : "Information",
                    MessageTemplate = "HTTP {Method} {Path} responded {StatusCode} in {Elapsed} ms",
                    Message = $"HTTP {context.Request.Method} {context.Request.Path} responded {status} in {stopwatch.ElapsedMilliseconds} ms",
                    RequestPath = $"{context.Request.Method} {context.Request.Path}",
                    RequestBody = SensitiveDataRedactor.Redact(requestBody),
                    ResponseBody = SensitiveDataRedactor.Redact(responseBody),
                    Exception = failure?.GetType().FullName,
                    UserId = context.User.GetUserId(),
                    ClientIp = context.Connection.RemoteIpAddress?.ToString(),
                    ElapsedMilliseconds = (int)stopwatch.ElapsedMilliseconds,
                    Properties = JsonSerializer.Serialize(new { StatusCode = status, context.TraceIdentifier, Query = context.Request.QueryString.Value })
                });
            }
        }

        private static bool IsJson(string? contentType) =>
            contentType != null && contentType.Contains("json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes queued request logs to the database in batches.</summary>
    public sealed class RequestLogWriter : BackgroundService
    {
        private readonly RequestLogQueue queue;
        private readonly IServiceScopeFactory scopes;
        private readonly ILogger<RequestLogWriter> logger;

        public RequestLogWriter(RequestLogQueue queue, IServiceScopeFactory scopes, ILogger<RequestLogWriter> logger)
        {
            this.queue = queue;
            this.scopes = scopes;
            this.logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var batch = new List<RequestLog>(200);
            try
            {
                while (await queue.Reader.WaitToReadAsync(stoppingToken))
                {
                    while (batch.Count < 200 && queue.Reader.TryRead(out var log))
                        batch.Add(log);
                    await FlushAsync(batch, stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Shutting down: save what is left without the cancelled token.
                while (queue.Reader.TryRead(out var log))
                    batch.Add(log);
                await FlushAsync(batch, CancellationToken.None);
            }
        }

        private async Task FlushAsync(List<RequestLog> batch, CancellationToken ct)
        {
            if (batch.Count == 0)
                return;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.RequestLogs.AddRange(batch);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not save {Count} request log entries.", batch.Count);
            }
            finally
            {
                batch.Clear();
            }
        }
    }
}
