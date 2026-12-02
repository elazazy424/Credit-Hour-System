using CHS.DAL;
using CHS.DAL.Entites;
using Credit_Hours_System.Api.CustomMiddlewareLogs;
using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

/// <summary>
/// Writes one row to the Logs table per API request (read by Power BI).
/// Bodies are redacted with <see cref="SensitiveDataRedactor"/>; account endpoints and the logs
/// endpoint itself never have their bodies stored. A failure to write the log never fails the request.
/// </summary>
public class RequestResponseLoggingMiddleware
{
    private static readonly PathString[] BodyExcludedPaths =
    {
        new("/api/Account"),
        new("/odata/Logs"),
        new("/swagger")
    };

    private readonly RequestDelegate _next;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RequestResponseLoggingMiddleware> _logger;

    public RequestResponseLoggingMiddleware(RequestDelegate next, IServiceScopeFactory scopeFactory, ILogger<RequestResponseLoggingMiddleware> logger)
    {
        _next = next;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task Invoke(HttpContext context)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/swagger"))
        {
            await _next(context);
            return;
        }

        var logBodies = !BodyExcludedPaths.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));
        var sw = Stopwatch.StartNew();
        var requestBody = logBodies ? SensitiveDataRedactor.Redact(await ReadRequestBodyAsync(context.Request)) : null;

        var originalBodyStream = context.Response.Body;
        using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        try
        {
            await _next(context);
            sw.Stop();

            var responseText = logBodies ? SensitiveDataRedactor.Redact(await ReadResponseBodyAsync(responseBody)) : null;

            await TryWriteLogAsync(new Log
            {
                Message = $"HTTP {context.Request.Method} {path} responded {context.Response.StatusCode} in {sw.ElapsedMilliseconds}ms",
                MessageTemplate = "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMilliseconds}ms",
                Level = context.Response.StatusCode >= 500 ? "Error" : context.Response.StatusCode >= 400 ? "Warning" : "Information",
                TimeStamp = DateTimeOffset.UtcNow,
                Properties = JsonSerializer.Serialize(new { Method = context.Request.Method, StatusCode = context.Response.StatusCode }),
                RequestPath = path,
                RequestBody = requestBody,
                ResponseBody = responseText,
                UserId = GetUserId(context),
                ClientIp = context.Connection.RemoteIpAddress?.ToString(),
                ElapsedMilliseconds = (int)sw.ElapsedMilliseconds
            });
        }
        catch (Exception ex)
        {
            sw.Stop();

            await TryWriteLogAsync(new Log
            {
                Message = ex.Message,
                MessageTemplate = "Unhandled exception at {Method} {Path} after {ElapsedMilliseconds}ms",
                Level = "Error",
                Exception = ex.ToString(),
                TimeStamp = DateTimeOffset.UtcNow,
                Properties = JsonSerializer.Serialize(new { Method = context.Request.Method, Path = path.Value }),
                RequestPath = path,
                RequestBody = requestBody,
                ResponseBody = string.Empty,
                UserId = GetUserId(context),
                ClientIp = context.Connection.RemoteIpAddress?.ToString(),
                ElapsedMilliseconds = (int)sw.ElapsedMilliseconds
            });

            throw; // Let the global exception handler produce the response.
        }
        finally
        {
            responseBody.Seek(0, SeekOrigin.Begin);
            await responseBody.CopyToAsync(originalBodyStream);
            context.Response.Body = originalBodyStream;
        }
    }

    private static string GetUserId(HttpContext context) =>
        context.User?.Identity?.IsAuthenticated == true
            ? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? context.User.Identity.Name ?? "Unknown"
            : "Anonymous";

    private async Task TryWriteLogAsync(Log log)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<CreditHoursSystemContext>();
            dbContext.Logs.Add(log);
            await dbContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not write request log to the database.");
        }
    }

    private static async Task<string> ReadRequestBodyAsync(HttpRequest request)
    {
        request.EnableBuffering();
        request.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Seek(0, SeekOrigin.Begin);
        return body;
    }

    private static async Task<string> ReadResponseBodyAsync(MemoryStream responseBody)
    {
        responseBody.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(responseBody, Encoding.UTF8, leaveOpen: true);
        var text = await reader.ReadToEndAsync();
        responseBody.Seek(0, SeekOrigin.Begin);
        return text;
    }
}
