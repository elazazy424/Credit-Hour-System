using Asp.Versioning;
using CHS.Api.Authorization;
using CHS.Api.Infrastructure;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CHS.Api.Controllers.V1
{
    /// <summary>Students and everything about one student: registration, timetable, waitlist, holds, transcript, degree audit.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/students")]
    public sealed class StudentsController : ApiControllerBase
    {
        private readonly IPeopleService people;
        private readonly IRegistrationService registration;
        private readonly ISchedulingService scheduling;
        private readonly IAcademicRecordService records;
        private readonly IDocumentService documents;
        private readonly IImportService import;

        public StudentsController(IPeopleService people, IRegistrationService registration, ISchedulingService scheduling,
            IAcademicRecordService records, IDocumentService documents, IImportService import)
        {
            this.people = people;
            this.registration = registration;
            this.scheduling = scheduling;
            this.records = records;
            this.documents = documents;
            this.import = import;
        }

        private Task<bool> CanViewAsync(int id) => CanAsync(new StudentResource(id), Policies.ViewStudent);
        private Task<bool> CanActAsync(int id) => CanAsync(new StudentResource(id), Policies.ActAsStudent);

        #region Records
        [HttpGet, Authorize(Policy = Policies.Staff)]
        public Task<PagedResult<StudentDto>> List([FromQuery] StudentQuery query, [FromQuery] PageRequest page, CancellationToken ct) =>
            people.GetStudentsAsync(query, page, ct);

        /// <summary>The signed-in student's own record.</summary>
        [HttpGet("me")]
        public async Task<ActionResult<StudentDetailsDto>> Me(CancellationToken ct) =>
            User.GetStudentId() is int id ? FromResult(await people.GetStudentAsync(id, ct)) : Failure(ResultStatus.NotFound, "Your account is not linked to a student.");

        [HttpGet("{id:int}")]
        public async Task<ActionResult<StudentDetailsDto>> Get(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await people.GetStudentAsync(id, ct)) : ForbiddenProblem();

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<StudentDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<StudentDto>> Create(StudentRequest request, CancellationToken ct) =>
            CreatedResult(await people.CreateStudentAsync(request, ct), nameof(Get), s => new { id = s.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<StudentDto>> Update(int id, StudentRequest request, CancellationToken ct) =>
            FromResult(await people.UpdateStudentAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await people.DeleteStudentAsync(id, ct));

        /// <summary>
        /// Imports students from .csv or .xlsx with columns StudentNumber, FullName, Email, NationalId, DateOfBirth, Phone,
        /// ProgramCode, AdvisorEmail, AdmissionYear, Status. All-or-nothing; use dryRun=true to only validate.
        /// </summary>
        [HttpPost("import"), Authorize(Policy = Policies.Staff)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<ActionResult<ImportResult>> Import(IFormFile file, [FromQuery] bool dryRun, CancellationToken ct)
        {
            await using var stream = file.OpenReadStream();
            var result = await import.ImportStudentsAsync(stream, file.FileName, dryRun, ct);
            return result.Errors.Count > 0 ? UnprocessableEntity(result) : Ok(result);
        }
        #endregion

        #region Registration
        /// <summary>Hours allowed and registered, registration window, holds and courses for a semester.</summary>
        [HttpGet("{id:int}/registration/{semesterId:int}")]
        public async Task<ActionResult<RegistrationSummaryDto>> Registration(int id, int semesterId, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await registration.GetSummaryAsync(id, semesterId, ct)) : ForbiddenProblem();

        /// <summary>Every section of the semester with whether the student can take it and, if not, why.</summary>
        [HttpGet("{id:int}/available-sections/{semesterId:int}")]
        public async Task<ActionResult<IReadOnlyList<AvailableSectionDto>>> AvailableSections(int id, int semesterId, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await registration.GetAvailableSectionsAsync(id, semesterId, ct)) : ForbiddenProblem();

        [HttpGet("{id:int}/enrollments")]
        public async Task<ActionResult<PagedResult<EnrollmentDto>>> Enrollments(int id, [FromQuery] int? semesterId, [FromQuery] PageRequest page, CancellationToken ct) =>
            await CanViewAsync(id) ? Ok(await registration.GetStudentEnrollmentsAsync(id, semesterId, page, ct)) : ForbiddenProblem();

        /// <summary>Registers in a section after checking holds, dates, prerequisites, hour limit, clashes and seats.</summary>
        [HttpPost("{id:int}/enrollments")]
        [EnableRateLimiting(RateLimitPolicies.Registration)]
        [ProducesResponseType<EnrollOutcomeDto>(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<EnrollOutcomeDto>> Enroll(int id, EnrollRequest request, CancellationToken ct) =>
            await CanActAsync(id) ? FromResult(await registration.EnrollAsync(id, request, ct)) : ForbiddenProblem();

        /// <summary>Drops (before add/drop deadline) or withdraws with W (before the withdraw deadline).</summary>
        [HttpDelete("{id:int}/enrollments/{enrollmentId:int}")]
        public async Task<ActionResult<EnrollmentDto>> Drop(int id, int enrollmentId, CancellationToken ct) =>
            await CanActAsync(id) ? FromResult(await registration.DropAsync(id, enrollmentId, ct)) : ForbiddenProblem();

        [HttpGet("{id:int}/timetable/{semesterId:int}")]
        public async Task<ActionResult<IReadOnlyList<TimetableEntryDto>>> Timetable(int id, int semesterId, CancellationToken ct) =>
            await CanViewAsync(id) ? Ok(await scheduling.GetStudentTimetableAsync(id, semesterId, ct)) : ForbiddenProblem();

        [HttpGet("{id:int}/waitlist")]
        public async Task<ActionResult<IReadOnlyList<WaitlistEntryDto>>> Waitlist(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? Ok(await registration.GetStudentWaitlistAsync(id, ct)) : ForbiddenProblem();

        /// <summary>Joins the waitlist of a full section. The first eligible student gets the next free seat automatically.</summary>
        [HttpPost("{id:int}/waitlist/{sectionId:int}")]
        public async Task<ActionResult<WaitlistEntryDto>> JoinWaitlist(int id, int sectionId, CancellationToken ct) =>
            await CanActAsync(id) ? FromResult(await registration.JoinWaitlistAsync(id, sectionId, ct)) : ForbiddenProblem();

        [HttpDelete("{id:int}/waitlist/entries/{entryId:int}")]
        public async Task<IActionResult> LeaveWaitlist(int id, int entryId, CancellationToken ct) =>
            await CanActAsync(id) ? FromResult(await registration.LeaveWaitlistAsync(id, entryId, ct)) : ForbiddenProblem();
        #endregion

        #region Holds
        [HttpGet("{id:int}/holds")]
        public async Task<ActionResult<IReadOnlyList<HoldDto>>> Holds(int id, [FromQuery] bool activeOnly, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await people.GetHoldsAsync(id, activeOnly, ct)) : ForbiddenProblem();

        [HttpPost("{id:int}/holds"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<HoldDto>> PlaceHold(int id, HoldRequest request, CancellationToken ct) =>
            FromResult(await people.PlaceHoldAsync(id, request, User.Identity?.Name, ct));

        [HttpDelete("{id:int}/holds/{holdId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> ReleaseHold(int id, int holdId, CancellationToken ct) =>
            FromResult(await people.ReleaseHoldAsync(id, holdId, User.Identity?.Name, ct));
        #endregion

        #region Academic record
        [HttpGet("{id:int}/transcript")]
        public async Task<ActionResult<TranscriptDto>> Transcript(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await records.GetTranscriptAsync(id, ct)) : ForbiddenProblem();

        [HttpGet("{id:int}/transcript.pdf")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
        public async Task<IActionResult> TranscriptPdf(int id, CancellationToken ct)
        {
            if (!await CanViewAsync(id))
                return ForbiddenProblem();
            var pdf = await documents.TranscriptPdfAsync(id, ct);
            return pdf.Succeeded ? File(pdf.Value!, "application/pdf", $"transcript-{id}.pdf") : Failure(pdf.Status, pdf.Message);
        }

        [HttpGet("{id:int}/enrollment-certificate/{semesterId:int}")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
        public async Task<IActionResult> EnrollmentCertificate(int id, int semesterId, CancellationToken ct)
        {
            if (!await CanViewAsync(id))
                return ForbiddenProblem();
            var pdf = await documents.EnrollmentCertificatePdfAsync(id, semesterId, ct);
            return pdf.Succeeded ? File(pdf.Value!, "application/pdf", $"enrollment-{id}-{semesterId}.pdf") : Failure(pdf.Status, pdf.Message);
        }

        /// <summary>Progress against the study plan and what is still needed to graduate.</summary>
        [HttpGet("{id:int}/degree-audit")]
        public async Task<ActionResult<DegreeAuditDto>> DegreeAudit(int id, CancellationToken ct) =>
            await CanViewAsync(id) ? FromResult(await records.GetDegreeAuditAsync(id, ct)) : ForbiddenProblem();
        #endregion
    }

    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/instructors")]
    public sealed class InstructorsController : ApiControllerBase
    {
        private readonly IPeopleService people;
        private readonly ISchedulingService scheduling;

        public InstructorsController(IPeopleService people, ISchedulingService scheduling)
        {
            this.people = people;
            this.scheduling = scheduling;
        }

        private bool IsSelfOrStaff(int id) => User.IsStaff() || User.GetInstructorId() == id;

        [HttpGet]
        public Task<PagedResult<InstructorDto>> List([FromQuery] int? departmentId, [FromQuery] string? search, [FromQuery] PageRequest page, CancellationToken ct) =>
            people.GetInstructorsAsync(departmentId, search, page, ct);

        [HttpGet("{id:int}")]
        public async Task<ActionResult<InstructorDto>> Get(int id, CancellationToken ct) => FromResult(await people.GetInstructorAsync(id, ct));

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<InstructorDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<InstructorDto>> Create(InstructorRequest request, CancellationToken ct) =>
            CreatedResult(await people.CreateInstructorAsync(request, ct), nameof(Get), i => new { id = i.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<InstructorDto>> Update(int id, InstructorRequest request, CancellationToken ct) =>
            FromResult(await people.UpdateInstructorAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await people.DeleteInstructorAsync(id, ct));

        [HttpGet("{id:int}/timetable/{semesterId:int}"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<IReadOnlyList<TimetableEntryDto>>> Timetable(int id, int semesterId, CancellationToken ct) =>
            IsSelfOrStaff(id) ? Ok(await scheduling.GetInstructorTimetableAsync(id, semesterId, ct)) : ForbiddenProblem();

        [HttpGet("{id:int}/advisees"), Authorize(Policy = Policies.Teaching)]
        public async Task<ActionResult<PagedResult<StudentDto>>> Advisees(int id, [FromQuery] PageRequest page, CancellationToken ct) =>
            IsSelfOrStaff(id) ? Ok(await people.GetAdviseesAsync(id, page, ct)) : ForbiddenProblem();
    }

    /// <summary>Who changed what and when (every change to academic data is recorded).</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/audit")]
    [Authorize(Policy = Policies.Staff)]
    public sealed class AuditController : ApiControllerBase
    {
        private readonly IPeopleService people;
        public AuditController(IPeopleService people) => this.people = people;

        /// <summary>Audit entries, newest first; filter by entity (e.g. "Enrollment") and key.</summary>
        [HttpGet]
        public Task<PagedResult<AuditEntryDto>> List([FromQuery] string? entity, [FromQuery] string? key, [FromQuery] PageRequest page, CancellationToken ct) =>
            people.GetAuditTrailAsync(entity, key, page, ct);
    }
}
