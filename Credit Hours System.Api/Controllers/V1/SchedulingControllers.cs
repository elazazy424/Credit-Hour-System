using Asp.Versioning;
using CHS.Api.Authorization;
using CHS.Api.Infrastructure;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CHS.Api.Controllers.V1
{
    /// <summary>Semesters and their academic calendar (registration window, add/drop and withdraw deadlines).</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/semesters")]
    public sealed class SemestersController : ApiControllerBase
    {
        private readonly ISchedulingService scheduling;
        public SemestersController(ISchedulingService scheduling) => this.scheduling = scheduling;

        [HttpGet]
        public Task<IReadOnlyList<SemesterDto>> List(CancellationToken ct) => scheduling.GetSemestersAsync(ct);

        /// <summary>The semester in progress, or the next one to start.</summary>
        [HttpGet("current")]
        public async Task<ActionResult<SemesterDto>> Current(CancellationToken ct) =>
            await scheduling.GetCurrentSemesterAsync(ct) is { } semester ? Ok(semester) : Failure(ResultStatus.NotFound, "No current or upcoming semester.");

        [HttpGet("{id:int}")]
        public async Task<ActionResult<SemesterDto>> Get(int id, CancellationToken ct) => FromResult(await scheduling.GetSemesterAsync(id, ct));

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<SemesterDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<SemesterDto>> Create(SemesterRequest request, CancellationToken ct) =>
            CreatedResult(await scheduling.CreateSemesterAsync(request, ct), nameof(Get), s => new { id = s.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<SemesterDto>> Update(int id, SemesterRequest request, CancellationToken ct) =>
            FromResult(await scheduling.UpdateSemesterAsync(id, request, ct));
    }

    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/rooms")]
    public sealed class RoomsController : ApiControllerBase
    {
        private readonly ISchedulingService scheduling;
        public RoomsController(ISchedulingService scheduling) => this.scheduling = scheduling;

        [HttpGet]
        public Task<IReadOnlyList<RoomDto>> List(CancellationToken ct) => scheduling.GetRoomsAsync(ct);

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<RoomDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<RoomDto>> Create(RoomRequest request, CancellationToken ct) => FromResult(await scheduling.CreateRoomAsync(request, ct));

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<RoomDto>> Update(int id, RoomRequest request, CancellationToken ct) => FromResult(await scheduling.UpdateRoomAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await scheduling.DeleteRoomAsync(id, ct));
    }

    /// <summary>Course sections: timetable, roster, waitlist, attendance and the grade workflow.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/sections")]
    public sealed class SectionsController : ApiControllerBase
    {
        private readonly ISchedulingService scheduling;
        private readonly IRegistrationService registration;
        private readonly IGradingService grading;

        public SectionsController(ISchedulingService scheduling, IRegistrationService registration, IGradingService grading)
        {
            this.scheduling = scheduling;
            this.registration = registration;
            this.grading = grading;
        }

        [HttpGet]
        public Task<PagedResult<SectionDto>> List([FromQuery] SectionQuery query, [FromQuery] PageRequest page, CancellationToken ct) =>
            scheduling.GetSectionsAsync(query, page, ct);

        [HttpGet("{id:int}")]
        public async Task<ActionResult<SectionDto>> Get(int id, CancellationToken ct) => FromResult(await scheduling.GetSectionAsync(id, ct));

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<SectionDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<SectionDto>> Create(SectionRequest request, CancellationToken ct) =>
            CreatedResult(await scheduling.CreateSectionAsync(request, ct), nameof(Get), s => new { id = s.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<SectionDto>> Update(int id, SectionUpdateRequest request, CancellationToken ct) =>
            FromResult(await scheduling.UpdateSectionAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await scheduling.DeleteSectionAsync(id, ct));

        /// <summary>Adds a weekly meeting. Rejected on room/instructor/section clashes or when the room is too small.</summary>
        [HttpPost("{id:int}/meetings"), Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<MeetingDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<MeetingDto>> AddMeeting(int id, MeetingRequest request, CancellationToken ct) =>
            FromResult(await scheduling.AddMeetingAsync(id, request, ct));

        [HttpDelete("{id:int}/meetings/{meetingId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> RemoveMeeting(int id, int meetingId, CancellationToken ct) =>
            FromResult(await scheduling.RemoveMeetingAsync(id, meetingId, ct));

        [HttpGet("{id:int}/roster"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<IReadOnlyList<EnrollmentDto>>> Roster(int id, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.TeachSection) ? Ok(await registration.GetRosterAsync(id, ct)) : ForbiddenProblem();

        [HttpGet("{id:int}/waitlist"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<IReadOnlyList<WaitlistEntryDto>>> Waitlist(int id, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.TeachSection) ? Ok(await registration.GetSectionWaitlistAsync(id, ct)) : ForbiddenProblem();

        #region Attendance
        [HttpGet("{id:int}/attendance"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<IReadOnlyList<AttendanceEntryDto>>> Attendance(int id, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.TeachSection) ? FromResult(await grading.GetAttendanceAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Records who was absent in a week. Too many absences bar the student from the final exam.</summary>
        [HttpPut("{id:int}/attendance"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<IReadOnlyList<AttendanceEntryDto>>> RecordAbsences(int id, RecordAbsencesRequest request, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.TeachSection) ? FromResult(await grading.RecordAbsencesAsync(id, request, ct)) : ForbiddenProblem();
        #endregion

        #region Grades
        [HttpGet("{id:int}/grades"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<GradeSheetDto>> GradeSheet(int id, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.TeachSection) || await CanAsync(new SectionResource(id), Policies.HeadOfSectionDepartment)
                ? FromResult(await grading.GetGradeSheetAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Saves draft marks (instructor). Totals and letters are calculated by the server.</summary>
        [HttpPut("{id:int}/grades"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<GradeSheetDto>> SaveDraft(int id, SaveGradesRequest request, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.TeachSection) ? FromResult(await grading.SaveDraftAsync(id, request, ct)) : ForbiddenProblem();

        /// <summary>Sends complete grades to the department head. Teaching assistants can't submit; a lecturer of the section does.</summary>
        [HttpPost("{id:int}/grades/submit"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<GradeSheetDto>> Submit(int id, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.SubmitSectionGrades) ? FromResult(await grading.SubmitAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Department head approves the submitted grades.</summary>
        [HttpPost("{id:int}/grades/approve"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<GradeSheetDto>> Approve(int id, CancellationToken ct) =>
            await CanAsync(new SectionResource(id), Policies.HeadOfSectionDepartment) ? FromResult(await grading.ApproveAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Department head (or registrar) returns grades to the instructor with a comment.</summary>
        [HttpPost("{id:int}/grades/return"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<GradeSheetDto>> Return(int id, ReturnGradesRequest request, CancellationToken ct) =>
            User.IsStaff() || await CanAsync(new SectionResource(id), Policies.HeadOfSectionDepartment)
                ? FromResult(await grading.ReturnAsync(id, request, ct)) : ForbiddenProblem();

        /// <summary>Registrar publishes approved grades: students see them, GPAs and standing are recalculated, grades lock.</summary>
        [HttpPost("{id:int}/grades/publish"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<GradeSheetDto>> Publish(int id, CancellationToken ct) => FromResult(await grading.PublishAsync(id, ct));
        #endregion
    }

    /// <summary>Single enrollments: advisor decisions and corrections of published grades.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/enrollments")]
    public sealed class EnrollmentsController : ApiControllerBase
    {
        private readonly IRegistrationService registration;
        private readonly IGradingService grading;

        public EnrollmentsController(IRegistrationService registration, IGradingService grading)
        {
            this.registration = registration;
            this.grading = grading;
        }

        /// <summary>Enrollments waiting for approval: an instructor sees their advisees', staff see all.</summary>
        [HttpGet("pending-approval"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<PagedResult<EnrollmentDto>>> PendingApproval([FromQuery] PageRequest page, CancellationToken ct)
        {
            int? advisorId = User.IsStaff() ? null : User.GetInstructorId();
            if (!User.IsStaff() && advisorId == null)
                return ForbiddenProblem("Your account is not linked to an instructor.");
            return await registration.GetPendingApprovalsAsync(advisorId, page, ct);
        }

        /// <summary>Advisor approves or rejects a registration. A rejection frees the seat for the waitlist.</summary>
        [HttpPost("{id:int}/decision"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<EnrollmentDto>> Decide(int id, AdvisorDecisionRequest request, CancellationToken ct) =>
            await CanAsync(new EnrollmentResource(id), Policies.AdviseEnrollment) ? FromResult(await registration.DecideAsync(id, request, ct)) : ForbiddenProblem();

        /// <summary>Changes a published grade. The reason is kept in the audit log and the student is notified.</summary>
        [HttpPut("{id:int}/grade-correction"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<GradeEntryDto>> CorrectGrade(int id, GradeCorrectionRequest request, CancellationToken ct) =>
            FromResult(await grading.CorrectAsync(id, request, ct));
    }
}
