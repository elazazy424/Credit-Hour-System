using Asp.Versioning;
using CHS.Api.Authorization;
using CHS.Api.Infrastructure;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace CHS.Api.Controllers.V1
{
    public sealed class ChatRequest
    {
        [Required, StringLength(1000, MinimumLength = 1)] public string Message { get; set; } = string.Empty;
    }

    public sealed record ChatResponse(string Reply);

    /// <summary>Help assistant for registration questions.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/chatbot")]
    public sealed class ChatBotController : ApiControllerBase
    {
        private readonly ChatBotService chatBot;
        public ChatBotController(ChatBotService chatBot) => this.chatBot = chatBot;

        [HttpPost]
        [EnableRateLimiting(RateLimitPolicies.ChatBot)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task<ActionResult<ChatResponse>> Ask(ChatRequest request, CancellationToken ct)
        {
            try
            {
                return new ChatResponse(await chatBot.AskAsync(request.Message, ct));
            }
            catch (ChatBotUnavailableException ex)
            {
                return Problem(detail: ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }
    }

    public sealed class FinanceHoldRequest
    {
        [Required, StringLength(20)] public string StudentNumber { get; set; } = string.Empty;

        /// <summary>true = the student owes money (place a financial hold); false = paid (release financial holds).</summary>
        public bool Blocked { get; set; }

        [StringLength(500)] public string? Reason { get; set; }
    }

    /// <summary>
    /// Inbound calls from other university systems, authenticated with the X-Api-Key header.
    /// Outbound events (enrollments, grades, holds) are sent to the webhooks in Outbox:Webhooks.
    /// </summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/integrations")]
    [AllowAnonymous]
    public sealed class IntegrationsController : ApiControllerBase
    {
        private readonly AppDbContext db;
        private readonly IPeopleService people;

        public IntegrationsController(AppDbContext db, IPeopleService people)
        {
            this.db = db;
            this.people = people;
        }

        /// <summary>Finance system reports whether a student is blocked for unpaid fees (key: Integrations:FinanceApiKey).</summary>
        [HttpPost("finance/holds")]
        [ApiKey("Integrations:FinanceApiKey", AppRoles.Admin, AppRoles.Registrar)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> FinanceHold(FinanceHoldRequest request, CancellationToken ct)
        {
            var studentId = await db.Students.Where(s => s.StudentNumber == request.StudentNumber).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct);
            if (studentId == null)
                return Failure(ResultStatus.NotFound, "Student not found.");

            var active = await db.Holds.Where(h => h.StudentId == studentId && h.Type == HoldType.Financial && h.ReleasedAt == null)
                .Select(h => h.Id).ToListAsync(ct);

            if (request.Blocked)
            {
                if (active.Count > 0)
                    return NoContent();
                var placed = await people.PlaceHoldAsync(studentId.Value,
                    new HoldRequest { Type = HoldType.Financial, Reason = request.Reason ?? "Outstanding balance (finance system).", BlocksRegistration = true },
                    "finance-integration", ct);
                return placed.Succeeded ? NoContent() : Failure(placed.Status, placed.Message);
            }

            foreach (var holdId in active)
                await people.ReleaseHoldAsync(studentId.Value, holdId, "finance-integration", ct);
            return NoContent();
        }
    }

    /// <summary>
    /// OData feed of API request logs for the Power BI report (GET /odata/Logs?$filter=...&amp;$top=...).
    /// Admins, or a client sending X-Api-Key equal to Logs:ApiKey.
    /// </summary>
    [ApiVersionNeutral]
    [AllowAnonymous]
    [ApiKey("Logs:ApiKey", AppRoles.Admin)]
    [ApiExplorerSettings(IgnoreApi = true)]
    public sealed class LogsController : ODataController
    {
        private readonly AppDbContext db;
        public LogsController(AppDbContext db) => this.db = db;

        [HttpGet]
        [EnableQuery(PageSize = 100, MaxTop = 1000)]
        public IQueryable<RequestLog> Get() => db.RequestLogs.AsNoTracking();
    }
}
