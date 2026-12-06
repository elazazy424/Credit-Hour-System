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
    /// Board decisions recorded by the registrar: late and semester withdrawals, accepted absence excuses,
    /// prerequisite waivers, enrollment suspensions and the final chance before dismissal.
    /// </summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}")]
    public sealed class AcademicActionsController : ApiControllerBase
    {
        private readonly IAcademicActionsService actions;

        public AcademicActionsController(IAcademicActionsService actions) => this.actions = actions;

        private Task<bool> CanViewAsync(int studentId) => CanAsync(new StudentResource(studentId), Policies.ViewStudent);

        /// <summary>Withdraws a student from a course after the deadline: W when the board accepted the excuse, otherwise F.</summary>
        [HttpPost("enrollments/{id:int}/late-withdrawal"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<EnrollmentDto>> LateWithdrawal(int id, LateWithdrawalRequest request, CancellationToken ct) =>
            FromResult(await actions.LateWithdrawAsync(id, request, ct));

        /// <summary>A barred student's excuse was accepted: the course becomes Incomplete (I) instead of F.</summary>
        [HttpPost("enrollments/{id:int}/absence-excuse"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<GradeEntryDto>> AbsenceExcuse(int id, BoardDecisionRequest request, CancellationToken ct) =>
            FromResult(await actions.ExcuseAbsenceAsync(id, request, ct));

        /// <summary>Withdraws the student from every course of a semester: W with an accepted excuse, otherwise F in all.</summary>
        [HttpPost("students/{id:int}/semester-withdrawal"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<IReadOnlyList<EnrollmentDto>>> SemesterWithdrawal(int id, SemesterWithdrawalRequest request, CancellationToken ct) =>
            FromResult(await actions.WithdrawSemesterAsync(id, request, ct));

        [HttpGet("students/{id:int}/prerequisite-waivers")]
        public async Task<ActionResult<IReadOnlyList<PrerequisiteWaiverDto>>> Waivers(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await actions.GetWaiversAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Lets the student take a course together with a prerequisite they failed; the pass is held until the prerequisite is passed.</summary>
        [HttpPost("students/{id:int}/prerequisite-waivers"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<PrerequisiteWaiverDto>> GrantWaiver(int id, PrerequisiteWaiverRequest request, CancellationToken ct) =>
            FromResult(await actions.GrantWaiverAsync(id, request, User.Identity?.Name, ct));

        [HttpDelete("students/{id:int}/prerequisite-waivers/{waiverId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> RevokeWaiver(int id, int waiverId, CancellationToken ct) =>
            FromResult(await actions.RevokeWaiverAsync(id, waiverId, ct));

        [HttpGet("students/{id:int}/suspensions")]
        public async Task<ActionResult<IReadOnlyList<SuspensionDto>>> Suspensions(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await actions.GetSuspensionsAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Suspends the student's enrollment for a regular semester (at most 4 in all).</summary>
        [HttpPost("students/{id:int}/suspensions"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<SuspensionDto>> Suspend(int id, SuspensionRequest request, CancellationToken ct) =>
            FromResult(await actions.SuspendAsync(id, request, User.Identity?.Name, ct));

        [HttpDelete("students/{id:int}/suspensions/{suspensionId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> CancelSuspension(int id, int suspensionId, CancellationToken ct) =>
            FromResult(await actions.CancelSuspensionAsync(id, suspensionId, ct));

        /// <summary>Gives a student facing dismissal (with 80% of the hours passed) two more regular semesters and a summer.</summary>
        [HttpPost("students/{id:int}/final-chance"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<StudentDto>> FinalChance(int id, FinalChanceRequest request, CancellationToken ct) =>
            FromResult(await actions.GrantFinalChanceAsync(id, request, ct));
    }
}
