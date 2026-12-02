using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CHS.Api.Infrastructure
{
    /// <summary>
    /// Turns unhandled exceptions into ProblemDetails. Concurrency conflicts become 409 so the client can reload
    /// and retry; everything else is a 500 whose details stay in the server log.
    /// </summary>
    public sealed class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> logger;
        private readonly IProblemDetailsService problemDetails;

        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails)
        {
            this.logger = logger;
            this.problemDetails = problemDetails;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            ProblemDetails problem;
            switch (exception)
            {
                case DbUpdateConcurrencyException:
                    logger.LogWarning("Concurrency conflict on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
                    problem = new ProblemDetails
                    {
                        Status = StatusCodes.Status409Conflict,
                        Title = "The data was changed by someone else.",
                        Detail = "Reload and try again."
                    };
                    break;
                case BadHttpRequestException bad:
                    problem = new ProblemDetails { Status = bad.StatusCode, Title = "Bad request.", Detail = bad.Message };
                    break;
                case OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested:
                    httpContext.Response.StatusCode = 499;
                    return true;
                default:
                    logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
                    problem = new ProblemDetails
                    {
                        Status = StatusCodes.Status500InternalServerError,
                        Title = "An unexpected error occurred.",
                        Detail = "The error has been logged. Please try again later."
                    };
                    break;
            }

            httpContext.Response.StatusCode = problem.Status!.Value;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, Exception = exception, ProblemDetails = problem });
        }
    }

    public static class SecurityHeaders
    {
        /// <summary>Headers that stop the API's responses being framed, sniffed or cached by shared caches.</summary>
        public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    var headers = context.Response.Headers;
                    headers["X-Content-Type-Options"] = "nosniff";
                    headers["X-Frame-Options"] = "DENY";
                    headers["Referrer-Policy"] = "no-referrer";
                    headers["Cross-Origin-Opener-Policy"] = "same-origin";
                    if (!context.Request.Path.StartsWithSegments("/swagger"))
                        headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
                    if (context.User.Identity?.IsAuthenticated == true)
                        headers.CacheControl = "no-store";
                    return Task.CompletedTask;
                });
                await next();
            });
    }
}
