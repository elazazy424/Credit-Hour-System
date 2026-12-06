using Asp.Versioning;
using CHS.Api.Authorization;
using CHS.Api.Infrastructure;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CHS.Api.Controllers.V1
{
    /// <summary>
    /// The registrar's bylaw duties: incompletes and make-up finals (art. 17), warnings for not registering (art. 11),
    /// minimum-load exceptions (art. 13), transferred courses (art. 3), cancelling small sections (art. 8) and the ranking (art. 12).
    /// </summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}")]
    public sealed class RegistrarController : ApiControllerBase
    {
        private readonly IRegistrarService registrar;

        public RegistrarController(IRegistrarService registrar) => this.registrar = registrar;

        private Task<bool> CanViewAsync(int studentId) => CanAsync(new StudentResource(studentId), Policies.ViewStudent);

        /// <summary>A final missed with an excuse brought within 2 days: I with 60% of the coursework marks, otherwise W.</summary>
        [HttpPost("enrollments/{id:int}/missed-final"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<GradeEntryDto>> MissedFinal(int id, MissedFinalRequest request, CancellationToken ct) =>
            FromResult(await registrar.RecordMissedFinalAsync(id, request, ct));

        /// <summary>Records the make-up final of an incomplete; it counts with the original coursework marks.</summary>
        [HttpPost("enrollments/{id:int}/makeup-final"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<GradeEntryDto>> MakeupFinal(int id, MakeupFinalRequest request, CancellationToken ct) =>
            FromResult(await registrar.RecordMakeupFinalAsync(id, request, ct));

        /// <summary>Turns incompletes whose make-up deadline has passed into W (also run daily in the background).</summary>
        [HttpPost("incompletes/expire"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<IncompleteExpiryDto>> ExpireIncompletes(CancellationToken ct) =>
            Ok(await registrar.ExpireIncompletesAsync(ct));

        /// <summary>After add/drop: warns every active student who didn't register for this regular semester.</summary>
        [HttpPost("semesters/{id:int}/non-registration-warnings"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<IReadOnlyList<NonRegistrationWarningDto>>> IssueNonRegistrationWarnings(int id, CancellationToken ct) =>
            FromResult(await registrar.IssueNonRegistrationWarningsAsync(id, User.Identity?.Name, ct));

        [HttpGet("students/{id:int}/non-registration-warnings")]
        public async Task<ActionResult<IReadOnlyList<NonRegistrationWarningDto>>> NonRegistrationWarnings(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await registrar.GetNonRegistrationWarningsAsync(id, ct)) : ForbiddenProblem();

        /// <summary>The board accepted the student's excuse for not registering: the warning is removed.</summary>
        [HttpPost("students/{id:int}/non-registration-warnings/{warningId:int}/excuse"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> ExcuseNonRegistration(int id, int warningId, BoardDecisionRequest request, CancellationToken ct) =>
            FromResult(await registrar.CancelNonRegistrationWarningAsync(id, warningId, request, ct));

        /// <summary>Students holding fewer hours than the semester's minimum (9 in a regular semester).</summary>
        [HttpGet("semesters/{id:int}/under-minimum-load"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<IReadOnlyList<UnderMinimumLoadDto>>> UnderMinimumLoad(int id, CancellationToken ct) =>
            FromResult(await registrar.GetUnderMinimumLoadAsync(id, ct));

        [HttpGet("students/{id:int}/minimum-load-exceptions")]
        public async Task<ActionResult<IReadOnlyList<MinimumLoadExceptionDto>>> MinimumLoadExceptions(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await registrar.GetMinimumLoadExceptionsAsync(id, ct)) : ForbiddenProblem();

        /// <summary>The board lets the student hold fewer than the minimum hours in a semester.</summary>
        [HttpPost("students/{id:int}/minimum-load-exceptions"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<MinimumLoadExceptionDto>> GrantMinimumLoadException(int id, MinimumLoadExceptionRequest request, CancellationToken ct) =>
            FromResult(await registrar.GrantMinimumLoadExceptionAsync(id, request, User.Identity?.Name, ct));

        [HttpDelete("students/{id:int}/minimum-load-exceptions/{exceptionId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> RevokeMinimumLoadException(int id, int exceptionId, CancellationToken ct) =>
            FromResult(await registrar.RevokeMinimumLoadExceptionAsync(id, exceptionId, ct));

        [HttpGet("students/{id:int}/transfer-credits")]
        public async Task<ActionResult<IReadOnlyList<TransferCreditDto>>> TransferCredits(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await registrar.GetTransferCreditsAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Counts a course passed elsewhere (after academic clearing; not after 75% of the hours).</summary>
        [HttpPost("students/{id:int}/transfer-credits"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<TransferCreditDto>> AddTransferCredit(int id, TransferCreditRequest request, CancellationToken ct) =>
            FromResult(await registrar.AddTransferCreditAsync(id, request, User.Identity?.Name, ct));

        [HttpDelete("students/{id:int}/transfer-credits/{transferId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> RemoveTransferCredit(int id, int transferId, CancellationToken ct) =>
            FromResult(await registrar.RemoveTransferCreditAsync(id, transferId, ct));

        /// <summary>Cancels a section too few students registered for; its students are dropped and notified.</summary>
        [HttpPost("sections/{id:int}/cancel"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<SectionDto>> CancelSection(int id, CancelSectionRequest request, CancellationToken ct) =>
            FromResult(await registrar.CancelSectionAsync(id, request, ct));

        /// <summary>The program's graduates ordered by cumulative GPA, with their rating and honours.</summary>
        [HttpGet("programs/{id:int}/ranking"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<IReadOnlyList<RankingEntryDto>>> Ranking(int id, CancellationToken ct) =>
            FromResult(await registrar.GetRankingAsync(id, ct));
    }
}
