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
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/faculties")]
    public sealed class FacultiesController : ApiControllerBase
    {
        private readonly ICatalogService catalog;
        public FacultiesController(ICatalogService catalog) => this.catalog = catalog;

        [HttpGet]
        public Task<IReadOnlyList<FacultyDto>> List(CancellationToken ct) => catalog.GetFacultiesAsync(ct);

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<FacultyDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<FacultyDto>> Create(FacultyRequest request, CancellationToken ct) =>
            FromResult(await catalog.CreateFacultyAsync(request, ct));

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<FacultyDto>> Update(int id, FacultyRequest request, CancellationToken ct) =>
            FromResult(await catalog.UpdateFacultyAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await catalog.DeleteFacultyAsync(id, ct));
    }

    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/departments")]
    public sealed class DepartmentsController : ApiControllerBase
    {
        private readonly ICatalogService catalog;
        public DepartmentsController(ICatalogService catalog) => this.catalog = catalog;

        [HttpGet]
        public Task<IReadOnlyList<DepartmentDto>> List([FromQuery] int? facultyId, CancellationToken ct) => catalog.GetDepartmentsAsync(facultyId, ct);

        [HttpGet("{id:int}")]
        public async Task<ActionResult<DepartmentDto>> Get(int id, CancellationToken ct) => FromResult(await catalog.GetDepartmentAsync(id, ct));

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<DepartmentDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<DepartmentDto>> Create(DepartmentRequest request, CancellationToken ct) =>
            CreatedResult(await catalog.CreateDepartmentAsync(request, ct), nameof(Get), d => new { id = d.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<DepartmentDto>> Update(int id, DepartmentRequest request, CancellationToken ct) =>
            FromResult(await catalog.UpdateDepartmentAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await catalog.DeleteDepartmentAsync(id, ct));
    }

    /// <summary>Degree programs and their study plans.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/programs")]
    public sealed class ProgramsController : ApiControllerBase
    {
        private readonly ICatalogService catalog;
        public ProgramsController(ICatalogService catalog) => this.catalog = catalog;

        [HttpGet]
        public Task<IReadOnlyList<ProgramDto>> List([FromQuery] int? departmentId, CancellationToken ct) => catalog.GetProgramsAsync(departmentId, ct);

        [HttpGet("{id:int}")]
        public async Task<ActionResult<ProgramDto>> Get(int id, CancellationToken ct) => FromResult(await catalog.GetProgramAsync(id, ct));

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<ProgramDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<ProgramDto>> Create(ProgramRequest request, CancellationToken ct) =>
            CreatedResult(await catalog.CreateProgramAsync(request, ct), nameof(Get), p => new { id = p.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<ProgramDto>> Update(int id, ProgramRequest request, CancellationToken ct) =>
            FromResult(await catalog.UpdateProgramAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await catalog.DeleteProgramAsync(id, ct));

        [HttpGet("{id:int}/study-plan")]
        public async Task<ActionResult<IReadOnlyList<StudyPlanCourseDto>>> StudyPlan(int id, CancellationToken ct) =>
            FromResult(await catalog.GetStudyPlanAsync(id, ct));

        /// <summary>Adds a course to the study plan, or changes its category/level.</summary>
        [HttpPut("{id:int}/study-plan"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> SetStudyPlanCourse(int id, StudyPlanCourseRequest request, CancellationToken ct) =>
            FromResult(await catalog.SetStudyPlanCourseAsync(id, request, ct));

        [HttpDelete("{id:int}/study-plan/{courseId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> RemoveStudyPlanCourse(int id, int courseId, CancellationToken ct) =>
            FromResult(await catalog.RemoveStudyPlanCourseAsync(id, courseId, ct));

        /// <summary>The parts of the program's hours (e.g. humanities 12, electives 21), with the plan's hours in each.</summary>
        [HttpGet("{id:int}/requirement-groups")]
        public async Task<ActionResult<IReadOnlyList<RequirementGroupDto>>> RequirementGroups(int id, CancellationToken ct) =>
            FromResult(await catalog.GetRequirementGroupsAsync(id, ct));

        [HttpPost("{id:int}/requirement-groups"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<RequirementGroupDto>> CreateRequirementGroup(int id, RequirementGroupRequest request, CancellationToken ct) =>
            FromResult(await catalog.CreateRequirementGroupAsync(id, request, ct));

        [HttpPut("{id:int}/requirement-groups/{groupId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<RequirementGroupDto>> UpdateRequirementGroup(int id, int groupId, RequirementGroupRequest request, CancellationToken ct) =>
            FromResult(await catalog.UpdateRequirementGroupAsync(id, groupId, request, ct));

        /// <summary>Deletes the group; its courses stay in the study plan without a group.</summary>
        [HttpDelete("{id:int}/requirement-groups/{groupId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> DeleteRequirementGroup(int id, int groupId, CancellationToken ct) =>
            FromResult(await catalog.DeleteRequirementGroupAsync(id, groupId, ct));
    }

    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/courses")]
    public sealed class CoursesController : ApiControllerBase
    {
        private readonly ICatalogService catalog;
        private readonly IImportService import;

        public CoursesController(ICatalogService catalog, IImportService import)
        {
            this.catalog = catalog;
            this.import = import;
        }

        [HttpGet]
        public Task<PagedResult<CourseDto>> List([FromQuery] CourseQuery query, [FromQuery] PageRequest page, CancellationToken ct) =>
            catalog.GetCoursesAsync(query, page, ct);

        [HttpGet("{id:int}")]
        public async Task<ActionResult<CourseDto>> Get(int id, CancellationToken ct) => FromResult(await catalog.GetCourseAsync(id, ct));

        [HttpPost, Authorize(Policy = Policies.Staff)]
        [ProducesResponseType<CourseDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<CourseDto>> Create(CourseRequest request, CancellationToken ct) =>
            CreatedResult(await catalog.CreateCourseAsync(request, ct), nameof(Get), c => new { id = c.Id, version = "1" });

        [HttpPut("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<ActionResult<CourseDto>> Update(int id, CourseRequest request, CancellationToken ct) =>
            FromResult(await catalog.UpdateCourseAsync(id, request, ct));

        [HttpDelete("{id:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct) => FromResult(await catalog.DeleteCourseAsync(id, ct));

        /// <summary>Adds a prerequisite or corequisite. Loops (A needs B needs A) are rejected.</summary>
        [HttpPost("{id:int}/requisites"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> AddRequisite(int id, RequisiteRequest request, CancellationToken ct) =>
            FromResult(await catalog.AddRequisiteAsync(id, request, ct));

        [HttpDelete("{id:int}/requisites/{requiredCourseId:int}"), Authorize(Policy = Policies.Staff)]
        public async Task<IActionResult> RemoveRequisite(int id, int requiredCourseId, CancellationToken ct) =>
            FromResult(await catalog.RemoveRequisiteAsync(id, requiredCourseId, ct));

        /// <summary>
        /// Imports courses from .csv or .xlsx with columns Code, Title, Description, CreditHours, DepartmentCode, IsActive.
        /// All-or-nothing; use dryRun=true to only validate.
        /// </summary>
        [HttpPost("import"), Authorize(Policy = Policies.Staff)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<ActionResult<ImportResult>> Import(IFormFile file, [FromQuery] bool dryRun, CancellationToken ct)
        {
            await using var stream = file.OpenReadStream();
            var result = await import.ImportCoursesAsync(stream, file.FileName, dryRun, ct);
            return result.Failed > 0 || result.Errors.Count > 0 ? UnprocessableEntity(result) : Ok(result);
        }
    }
}
