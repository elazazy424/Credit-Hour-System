using CHS.BLL.Policies;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.DAL;
using CHS.DAL.Entities;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace CHS.BLL.Services
{
    public interface ICatalogService
    {
        Task<IReadOnlyList<FacultyDto>> GetFacultiesAsync(CancellationToken ct = default);
        Task<Result<FacultyDto>> CreateFacultyAsync(FacultyRequest request, CancellationToken ct = default);
        Task<Result<FacultyDto>> UpdateFacultyAsync(int id, FacultyRequest request, CancellationToken ct = default);
        Task<Result> DeleteFacultyAsync(int id, CancellationToken ct = default);

        Task<IReadOnlyList<DepartmentDto>> GetDepartmentsAsync(int? facultyId, CancellationToken ct = default);
        Task<Result<DepartmentDto>> GetDepartmentAsync(int id, CancellationToken ct = default);
        Task<Result<DepartmentDto>> CreateDepartmentAsync(DepartmentRequest request, CancellationToken ct = default);
        Task<Result<DepartmentDto>> UpdateDepartmentAsync(int id, DepartmentRequest request, CancellationToken ct = default);
        Task<Result> DeleteDepartmentAsync(int id, CancellationToken ct = default);

        Task<IReadOnlyList<ProgramDto>> GetProgramsAsync(int? departmentId, CancellationToken ct = default);
        Task<Result<ProgramDto>> GetProgramAsync(int id, CancellationToken ct = default);
        Task<Result<ProgramDto>> CreateProgramAsync(ProgramRequest request, CancellationToken ct = default);
        Task<Result<ProgramDto>> UpdateProgramAsync(int id, ProgramRequest request, CancellationToken ct = default);
        Task<Result> DeleteProgramAsync(int id, CancellationToken ct = default);
        Task<Result<IReadOnlyList<StudyPlanCourseDto>>> GetStudyPlanAsync(int programId, CancellationToken ct = default);
        Task<Result> SetStudyPlanCourseAsync(int programId, StudyPlanCourseRequest request, CancellationToken ct = default);
        Task<Result> RemoveStudyPlanCourseAsync(int programId, int courseId, CancellationToken ct = default);
        Task<Result<IReadOnlyList<RequirementGroupDto>>> GetRequirementGroupsAsync(int programId, CancellationToken ct = default);
        Task<Result<RequirementGroupDto>> CreateRequirementGroupAsync(int programId, RequirementGroupRequest request, CancellationToken ct = default);
        Task<Result<RequirementGroupDto>> UpdateRequirementGroupAsync(int programId, int groupId, RequirementGroupRequest request, CancellationToken ct = default);
        Task<Result> DeleteRequirementGroupAsync(int programId, int groupId, CancellationToken ct = default);

        Task<PagedResult<CourseDto>> GetCoursesAsync(CourseQuery query, PageRequest page, CancellationToken ct = default);
        Task<Result<CourseDto>> GetCourseAsync(int id, CancellationToken ct = default);
        Task<Result<CourseDto>> CreateCourseAsync(CourseRequest request, CancellationToken ct = default);
        Task<Result<CourseDto>> UpdateCourseAsync(int id, CourseRequest request, CancellationToken ct = default);
        Task<Result> DeleteCourseAsync(int id, CancellationToken ct = default);
        Task<Result> AddRequisiteAsync(int courseId, RequisiteRequest request, CancellationToken ct = default);
        Task<Result> RemoveRequisiteAsync(int courseId, int requiredCourseId, CancellationToken ct = default);
    }

    public sealed class CatalogService : ICatalogService
    {
        private readonly AppDbContext db;

        public CatalogService(AppDbContext db)
        {
            this.db = db;
        }

        #region Faculties
        public async Task<IReadOnlyList<FacultyDto>> GetFacultiesAsync(CancellationToken ct = default) =>
            await db.Faculties.AsNoTracking().OrderBy(f => f.Name).Select(f => new FacultyDto(f.Id, f.Code, f.Name)).ToListAsync(ct);

        public async Task<Result<FacultyDto>> CreateFacultyAsync(FacultyRequest request, CancellationToken ct = default)
        {
            var code = Normalize(request.Code);
            if (await db.Faculties.AnyAsync(f => f.Code == code, ct))
                return Result<FacultyDto>.Conflict($"A faculty with code {code} already exists.");

            var faculty = new Faculty { Code = code, Name = request.Name.Trim() };
            db.Faculties.Add(faculty);
            await db.SaveChangesAsync(ct);
            return Result<FacultyDto>.Created(new FacultyDto(faculty.Id, faculty.Code, faculty.Name));
        }

        public async Task<Result<FacultyDto>> UpdateFacultyAsync(int id, FacultyRequest request, CancellationToken ct = default)
        {
            var faculty = await db.Faculties.FindAsync(new object[] { id }, ct);
            if (faculty == null)
                return Result<FacultyDto>.NotFound("Faculty not found.");

            var code = Normalize(request.Code);
            if (await db.Faculties.AnyAsync(f => f.Code == code && f.Id != id, ct))
                return Result<FacultyDto>.Conflict($"A faculty with code {code} already exists.");

            faculty.Code = code;
            faculty.Name = request.Name.Trim();
            await db.SaveChangesAsync(ct);
            return Result<FacultyDto>.Ok(new FacultyDto(faculty.Id, faculty.Code, faculty.Name));
        }

        public async Task<Result> DeleteFacultyAsync(int id, CancellationToken ct = default)
        {
            var faculty = await db.Faculties.FindAsync(new object[] { id }, ct);
            if (faculty == null)
                return Result.NotFound("Faculty not found.");
            if (await db.Departments.AnyAsync(d => d.FacultyId == id, ct))
                return Result.Conflict("The faculty still has departments.");

            db.Faculties.Remove(faculty);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Departments
        // Filter and sort on the entity, then project: EF Core can't translate filters on a record built by its constructor.
        private IQueryable<DepartmentDto> DepartmentQuery(Expression<Func<Department, bool>> filter) =>
            db.Departments.AsNoTracking().Where(filter).OrderBy(d => d.Name).Select(d => new DepartmentDto(d.Id, d.Code, d.Name, d.FacultyId, d.Faculty!.Name,
                d.HeadInstructorId, d.HeadInstructor != null ? d.HeadInstructor.FullName : null));

        public async Task<IReadOnlyList<DepartmentDto>> GetDepartmentsAsync(int? facultyId, CancellationToken ct = default) =>
            await DepartmentQuery(d => facultyId == null || d.FacultyId == facultyId).ToListAsync(ct);

        public async Task<Result<DepartmentDto>> GetDepartmentAsync(int id, CancellationToken ct = default)
        {
            var dto = await DepartmentQuery(d => d.Id == id).FirstOrDefaultAsync(ct);
            return dto == null ? Result<DepartmentDto>.NotFound("Department not found.") : Result<DepartmentDto>.Ok(dto);
        }

        public async Task<Result<DepartmentDto>> CreateDepartmentAsync(DepartmentRequest request, CancellationToken ct = default)
        {
            var department = new Department();
            var check = await ApplyDepartmentAsync(department, request, null, ct);
            if (check != null)
                return check;

            db.Departments.Add(department);
            await db.SaveChangesAsync(ct);
            var dto = await DepartmentQuery(d => d.Id == department.Id).FirstAsync(ct);
            return Result<DepartmentDto>.Created(dto);
        }

        public async Task<Result<DepartmentDto>> UpdateDepartmentAsync(int id, DepartmentRequest request, CancellationToken ct = default)
        {
            var department = await db.Departments.FindAsync(new object[] { id }, ct);
            if (department == null)
                return Result<DepartmentDto>.NotFound("Department not found.");

            var check = await ApplyDepartmentAsync(department, request, id, ct);
            if (check != null)
                return check;

            await db.SaveChangesAsync(ct);
            return Result<DepartmentDto>.Ok(await DepartmentQuery(d => d.Id == id).FirstAsync(ct));
        }

        private async Task<Result?> ApplyDepartmentAsync(Department department, DepartmentRequest request, int? id, CancellationToken ct)
        {
            var code = Normalize(request.Code);
            if (await db.Departments.AnyAsync(d => d.Code == code && d.Id != id, ct))
                return Result.Conflict($"A department with code {code} already exists.");
            if (!await db.Faculties.AnyAsync(f => f.Id == request.FacultyId, ct))
                return Result.NotFound("Faculty not found.");
            if (request.HeadInstructorId != null && !await db.Instructors.AnyAsync(i => i.Id == request.HeadInstructorId, ct))
                return Result.NotFound("Head instructor not found.");

            department.Code = code;
            department.Name = request.Name.Trim();
            department.FacultyId = request.FacultyId;
            department.HeadInstructorId = request.HeadInstructorId;
            return null;
        }

        public async Task<Result> DeleteDepartmentAsync(int id, CancellationToken ct = default)
        {
            var department = await db.Departments.FindAsync(new object[] { id }, ct);
            if (department == null)
                return Result.NotFound("Department not found.");
            if (await db.Courses.AnyAsync(c => c.DepartmentId == id, ct) ||
                await db.Programs.AnyAsync(p => p.DepartmentId == id, ct) ||
                await db.Instructors.AnyAsync(i => i.DepartmentId == id, ct))
                return Result.Conflict("The department still has courses, programs or instructors.");

            db.Departments.Remove(department);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Programs
        private IQueryable<ProgramDto> ProgramQuery(Expression<Func<AcademicProgram, bool>> filter) =>
            db.Programs.AsNoTracking().Where(filter).OrderBy(p => p.Name).Select(p => new ProgramDto(p.Id, p.Code, p.Name, p.DepartmentId, p.Department!.Name,
                p.RequiredCreditHours, p.RequiredElectiveHours, p.MinimumGraduationGpa,
                p.ScienceTrackMathCourseId, p.ScienceTrackMathCourse != null ? p.ScienceTrackMathCourse.Code : null));

        public async Task<IReadOnlyList<ProgramDto>> GetProgramsAsync(int? departmentId, CancellationToken ct = default) =>
            await ProgramQuery(p => departmentId == null || p.DepartmentId == departmentId).ToListAsync(ct);

        public async Task<Result<ProgramDto>> GetProgramAsync(int id, CancellationToken ct = default)
        {
            var dto = await ProgramQuery(p => p.Id == id).FirstOrDefaultAsync(ct);
            return dto == null ? Result<ProgramDto>.NotFound("Program not found.") : Result<ProgramDto>.Ok(dto);
        }

        public async Task<Result<ProgramDto>> CreateProgramAsync(ProgramRequest request, CancellationToken ct = default)
        {
            var program = new AcademicProgram();
            var check = await ApplyProgramAsync(program, request, null, ct);
            if (check != null)
                return check;

            db.Programs.Add(program);
            await db.SaveChangesAsync(ct);
            return Result<ProgramDto>.Created(await ProgramQuery(p => p.Id == program.Id).FirstAsync(ct));
        }

        public async Task<Result<ProgramDto>> UpdateProgramAsync(int id, ProgramRequest request, CancellationToken ct = default)
        {
            var program = await db.Programs.FindAsync(new object[] { id }, ct);
            if (program == null)
                return Result<ProgramDto>.NotFound("Program not found.");

            var check = await ApplyProgramAsync(program, request, id, ct);
            if (check != null)
                return check;

            await db.SaveChangesAsync(ct);
            return Result<ProgramDto>.Ok(await ProgramQuery(p => p.Id == id).FirstAsync(ct));
        }

        private async Task<Result?> ApplyProgramAsync(AcademicProgram program, ProgramRequest request, int? id, CancellationToken ct)
        {
            var code = Normalize(request.Code);
            if (await db.Programs.AnyAsync(p => p.Code == code && p.Id != id, ct))
                return Result.Conflict($"A program with code {code} already exists.");
            if (!await db.Departments.AnyAsync(d => d.Id == request.DepartmentId, ct))
                return Result.NotFound("Department not found.");
            if (request.RequiredElectiveHours > request.RequiredCreditHours)
                return Result.Invalid("Elective hours cannot exceed the total required hours.");
            if (request.ScienceTrackMathCourseId != null && !await db.Courses.AnyAsync(c => c.Id == request.ScienceTrackMathCourseId, ct))
                return Result.NotFound("The science-track math course was not found.");

            program.Code = code;
            program.Name = request.Name.Trim();
            program.DepartmentId = request.DepartmentId;
            program.RequiredCreditHours = request.RequiredCreditHours;
            program.RequiredElectiveHours = request.RequiredElectiveHours;
            program.MinimumGraduationGpa = request.MinimumGraduationGpa;
            program.ScienceTrackMathCourseId = request.ScienceTrackMathCourseId;
            return null;
        }

        public async Task<Result> DeleteProgramAsync(int id, CancellationToken ct = default)
        {
            var program = await db.Programs.FindAsync(new object[] { id }, ct);
            if (program == null)
                return Result.NotFound("Program not found.");
            if (await db.Students.AnyAsync(s => s.ProgramId == id, ct))
                return Result.Conflict("Students are registered in this program.");

            db.Programs.Remove(program);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<Result<IReadOnlyList<StudyPlanCourseDto>>> GetStudyPlanAsync(int programId, CancellationToken ct = default)
        {
            if (!await db.Programs.AnyAsync(p => p.Id == programId, ct))
                return Result<IReadOnlyList<StudyPlanCourseDto>>.NotFound("Program not found.");

            var plan = await db.StudyPlanCourses.AsNoTracking()
                .Where(s => s.ProgramId == programId)
                .OrderBy(s => s.RecommendedLevel).ThenBy(s => s.RecommendedSemester ?? 3).ThenBy(s => s.Course!.Code)
                .Select(s => new StudyPlanCourseDto(s.CourseId, s.Course!.Code, s.Course.Title, s.Course.CreditHours, s.Category, s.RecommendedLevel,
                    s.RecommendedSemester, s.RequirementGroupId, s.RequirementGroup != null ? s.RequirementGroup.Name : null))
                .ToListAsync(ct);
            return Result<IReadOnlyList<StudyPlanCourseDto>>.Ok(plan);
        }

        public async Task<Result> SetStudyPlanCourseAsync(int programId, StudyPlanCourseRequest request, CancellationToken ct = default)
        {
            if (!await db.Programs.AnyAsync(p => p.Id == programId, ct))
                return Result.NotFound("Program not found.");
            if (!await db.Courses.AnyAsync(c => c.Id == request.CourseId, ct))
                return Result.NotFound("Course not found.");
            if (request.RequirementGroupId is int groupId && !await db.RequirementGroups.AnyAsync(g => g.Id == groupId && g.ProgramId == programId, ct))
                return Result.NotFound("Requirement group not found in this program.");

            // Art. 15: a prerequisite of another course in the plan must be mandatory.
            if (request.Category == CourseCategory.Elective)
            {
                var needs = await db.CourseRequisites.AsNoTracking()
                    .Where(r => r.RequiredCourseId == request.CourseId && r.Type == RequisiteType.Prerequisite &&
                                db.StudyPlanCourses.Any(p => p.ProgramId == programId && p.CourseId == r.CourseId))
                    .Select(r => r.Course!.Code).ToListAsync(ct);
                if (needs.Count > 0)
                    return Result.Invalid($"The course is a prerequisite of {string.Join(", ", needs)} in this program, so it must be mandatory (bylaw art. 15).");
            }

            var entry = await db.StudyPlanCourses.FindAsync(new object[] { programId, request.CourseId }, ct);
            if (entry == null)
            {
                entry = new StudyPlanCourse { ProgramId = programId, CourseId = request.CourseId };
                db.StudyPlanCourses.Add(entry);
            }
            entry.Category = request.Category;
            entry.RecommendedLevel = request.RecommendedLevel;
            entry.RecommendedSemester = request.RecommendedSemester;
            entry.RequirementGroupId = request.RequirementGroupId;
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<Result> RemoveStudyPlanCourseAsync(int programId, int courseId, CancellationToken ct = default)
        {
            var entry = await db.StudyPlanCourses.FindAsync(new object[] { programId, courseId }, ct);
            if (entry == null)
                return Result.NotFound("The course is not in this study plan.");

            db.StudyPlanCourses.Remove(entry);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        private IQueryable<RequirementGroupDto> GroupQuery(Expression<Func<ProgramRequirementGroup, bool>> filter) =>
            db.RequirementGroups.AsNoTracking().Where(filter).OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
                .Select(g => new RequirementGroupDto(g.Id, g.ProgramId, g.Name, g.RequiredHours, g.SortOrder,
                    db.StudyPlanCourses.Where(p => p.RequirementGroupId == g.Id).Sum(p => (int?)p.Course!.CreditHours) ?? 0));

        public async Task<Result<IReadOnlyList<RequirementGroupDto>>> GetRequirementGroupsAsync(int programId, CancellationToken ct = default)
        {
            if (!await db.Programs.AnyAsync(p => p.Id == programId, ct))
                return Result<IReadOnlyList<RequirementGroupDto>>.NotFound("Program not found.");
            return Result<IReadOnlyList<RequirementGroupDto>>.Ok(await GroupQuery(g => g.ProgramId == programId).ToListAsync(ct));
        }

        public async Task<Result<RequirementGroupDto>> CreateRequirementGroupAsync(int programId, RequirementGroupRequest request, CancellationToken ct = default)
        {
            if (!await db.Programs.AnyAsync(p => p.Id == programId, ct))
                return Result<RequirementGroupDto>.NotFound("Program not found.");
            var name = request.Name.Trim();
            if (await db.RequirementGroups.AnyAsync(g => g.ProgramId == programId && g.Name == name, ct))
                return Result<RequirementGroupDto>.Conflict($"The program already has a group named {name}.");

            var group = new ProgramRequirementGroup { ProgramId = programId, Name = name, RequiredHours = request.RequiredHours, SortOrder = request.SortOrder };
            db.RequirementGroups.Add(group);
            await db.SaveChangesAsync(ct);
            return Result<RequirementGroupDto>.Created(await GroupQuery(g => g.Id == group.Id).FirstAsync(ct));
        }

        public async Task<Result<RequirementGroupDto>> UpdateRequirementGroupAsync(int programId, int groupId, RequirementGroupRequest request, CancellationToken ct = default)
        {
            var group = await db.RequirementGroups.FirstOrDefaultAsync(g => g.Id == groupId && g.ProgramId == programId, ct);
            if (group == null)
                return Result<RequirementGroupDto>.NotFound("Requirement group not found.");
            var name = request.Name.Trim();
            if (await db.RequirementGroups.AnyAsync(g => g.ProgramId == programId && g.Name == name && g.Id != groupId, ct))
                return Result<RequirementGroupDto>.Conflict($"The program already has a group named {name}.");

            group.Name = name;
            group.RequiredHours = request.RequiredHours;
            group.SortOrder = request.SortOrder;
            await db.SaveChangesAsync(ct);
            return Result<RequirementGroupDto>.Ok(await GroupQuery(g => g.Id == groupId).FirstAsync(ct));
        }

        /// <summary>Deletes the group; its courses stay in the plan without a group.</summary>
        public async Task<Result> DeleteRequirementGroupAsync(int programId, int groupId, CancellationToken ct = default)
        {
            var group = await db.RequirementGroups.FirstOrDefaultAsync(g => g.Id == groupId && g.ProgramId == programId, ct);
            if (group == null)
                return Result.NotFound("Requirement group not found.");

            foreach (var entry in await db.StudyPlanCourses.Where(p => p.RequirementGroupId == groupId).ToListAsync(ct))
                entry.RequirementGroupId = null;
            db.RequirementGroups.Remove(group);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Courses
        private IQueryable<CourseDto> CourseQuery(IQueryable<Course> source) =>
            source.AsNoTracking().Select(c => new CourseDto(c.Id, c.Code, c.Title, c.Description, c.CreditHours, c.IsActive,
                c.HasPracticalExam, c.DepartmentId, c.Department!.Name,
                c.Requisites.Select(r => new RequisiteDto(r.RequiredCourseId, r.RequiredCourse!.Code, r.RequiredCourse.Title, r.Type)).ToList(),
                c.IsPassFail, c.MinimumEarnedHours, c.IsHumanities, c.ContinuesCourseId,
                c.ContinuesCourse != null ? c.ContinuesCourse.Code : null,
                c.LectureHours, c.ExerciseHours, c.PracticalHours));

        public Task<PagedResult<CourseDto>> GetCoursesAsync(CourseQuery query, PageRequest page, CancellationToken ct = default)
        {
            var courses = db.Courses.AsQueryable();
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim();
                courses = courses.Where(c => c.Code.Contains(term) || c.Title.Contains(term));
            }
            if (query.DepartmentId != null)
                courses = courses.Where(c => c.DepartmentId == query.DepartmentId);
            if (query.IsActive != null)
                courses = courses.Where(c => c.IsActive == query.IsActive);

            return CourseQuery(courses.OrderBy(c => c.Code)).ToPagedAsync(page, ct);
        }

        public async Task<Result<CourseDto>> GetCourseAsync(int id, CancellationToken ct = default)
        {
            var dto = await CourseQuery(db.Courses.Where(c => c.Id == id)).FirstOrDefaultAsync(ct);
            return dto == null ? Result<CourseDto>.NotFound("Course not found.") : Result<CourseDto>.Ok(dto);
        }

        public async Task<Result<CourseDto>> CreateCourseAsync(CourseRequest request, CancellationToken ct = default)
        {
            var course = new Course();
            var check = await ApplyCourseAsync(course, request, null, ct);
            if (check != null)
                return check;

            db.Courses.Add(course);
            await db.SaveChangesAsync(ct);
            return Result<CourseDto>.Created((await GetCourseAsync(course.Id, ct)).Value!);
        }

        public async Task<Result<CourseDto>> UpdateCourseAsync(int id, CourseRequest request, CancellationToken ct = default)
        {
            var course = await db.Courses.FindAsync(new object[] { id }, ct);
            if (course == null)
                return Result<CourseDto>.NotFound("Course not found.");

            var check = await ApplyCourseAsync(course, request, id, ct);
            if (check != null)
                return check;

            await db.SaveChangesAsync(ct);
            return await GetCourseAsync(id, ct);
        }

        private async Task<Result?> ApplyCourseAsync(Course course, CourseRequest request, int? id, CancellationToken ct)
        {
            var code = Normalize(request.Code);
            if (await db.Courses.AnyAsync(c => c.Code == code && c.Id != id, ct))
                return Result.Conflict($"A course with code {code} already exists.");
            if (!await db.Departments.AnyAsync(d => d.Id == request.DepartmentId, ct))
                return Result.NotFound("Department not found.");
            if (id != null && course.CreditHours != request.CreditHours &&
                await db.Enrollments.AnyAsync(e => e.Section!.CourseId == id && e.Status == EnrollmentStatus.Completed, ct))
                return Result.Conflict("Credit hours cannot change after grades have been published for this course; create a new course instead.");
            if (id != null && course.IsPassFail != request.IsPassFail &&
                await db.Sections.AnyAsync(s => s.CourseId == id && s.GradeStatus != GradeStatus.NotEntered, ct))
                return Result.Conflict("Grades were already entered for this course, so it can't switch between pass/fail and letter grades.");
            if (id != null && course.HasPracticalExam != request.HasPracticalExam &&
                await db.Sections.AnyAsync(s => s.CourseId == id && s.GradeStatus != GradeStatus.NotEntered && s.GradeStatus != GradeStatus.Published, ct))
                return Result.Conflict("Marks are being entered for this course; finish or clear them before changing whether it has a practical exam.");

            // Arts. 24 and 25, checked when a course is created or its hours or kind change (older courses keep theirs).
            if (id == null || course.CreditHours != request.CreditHours || course.IsHumanities != request.IsHumanities || course.IsPassFail != request.IsPassFail)
            {
                if (CoursePolicy.HoursProblem(request.CreditHours, request.IsHumanities, request.IsPassFail) is string hoursProblem)
                    return Result.Invalid(hoursProblem);
            }
            if (request.ContinuesCourseId is int continues)
            {
                if (continues == id)
                    return Result.Invalid("A course cannot continue itself.");
                var first = await db.Courses.AsNoTracking().Where(c => c.Id == continues).Select(c => new { c.ContinuesCourseId }).FirstOrDefaultAsync(ct);
                if (first == null)
                    return Result.NotFound("The course it continues was not found.");
                if (id != null && first.ContinuesCourseId == id)
                    return Result.Invalid("That course already continues this one.");
            }

            course.Code = code;
            course.Title = request.Title.Trim();
            course.Description = request.Description?.Trim();
            course.CreditHours = request.CreditHours;
            course.DepartmentId = request.DepartmentId;
            course.IsActive = request.IsActive;
            course.HasPracticalExam = request.HasPracticalExam;
            course.IsPassFail = request.IsPassFail;
            course.MinimumEarnedHours = request.MinimumEarnedHours;
            course.IsHumanities = request.IsHumanities;
            course.ContinuesCourseId = request.ContinuesCourseId;
            course.LectureHours = request.LectureHours;
            course.ExerciseHours = request.ExerciseHours;
            course.PracticalHours = request.PracticalHours;
            return null;
        }

        public async Task<Result> DeleteCourseAsync(int id, CancellationToken ct = default)
        {
            var course = await db.Courses.FindAsync(new object[] { id }, ct);
            if (course == null)
                return Result.NotFound("Course not found.");
            if (await db.Sections.AnyAsync(s => s.CourseId == id, ct))
                return Result.Conflict("The course has sections. Mark it inactive instead of deleting it.");
            if (await db.Courses.AnyAsync(c => c.ContinuesCourseId == id, ct))
                return Result.Conflict("Another course continues this one.");
            if (await db.CourseRequisites.AnyAsync(r => r.RequiredCourseId == id, ct) ||
                await db.StudyPlanCourses.AnyAsync(s => s.CourseId == id, ct))
                return Result.Conflict("Other courses or study plans use this course.");

            db.Courses.Remove(course);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<Result> AddRequisiteAsync(int courseId, RequisiteRequest request, CancellationToken ct = default)
        {
            if (courseId == request.RequiredCourseId)
                return Result.Invalid("A course cannot require itself.");
            var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == courseId, ct);
            var required = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.RequiredCourseId, ct);
            if (course == null || required == null)
                return Result.NotFound("Course not found.");
            if (request.Type == RequisiteType.Prerequisite)
            {
                // Art. 15: the prerequisite is a mandatory course of the same program, with a lower code.
                if (!CoursePolicy.PrerequisiteLevelAllowed(course.Code, required.Code))
                    return Result.Invalid($"{required.Code} is a higher level than {course.Code}; a prerequisite must have a lower code (bylaw art. 15).");
                var plans = await db.StudyPlanCourses.AsNoTracking().Where(p => p.CourseId == courseId)
                    .Select(p => new
                    {
                        p.Program!.Code,
                        Required = db.StudyPlanCourses.Where(q => q.ProgramId == p.ProgramId && q.CourseId == request.RequiredCourseId)
                            .Select(q => (CourseCategory?)q.Category).FirstOrDefault()
                    })
                    .ToListAsync(ct);
                var outside = plans.Where(p => p.Required != CourseCategory.Mandatory).Select(p => p.Code).ToList();
                if (outside.Count > 0)
                    return Result.Invalid($"{required.Code} must be a mandatory course of {string.Join(", ", outside)} to be a prerequisite of {course.Code} (bylaw art. 15).");
            }
            if (await db.CourseRequisites.AnyAsync(r => r.CourseId == courseId && r.RequiredCourseId == request.RequiredCourseId, ct))
                return Result.Conflict("This requisite already exists.");
            if (await CreatesCycleAsync(courseId, request.RequiredCourseId, ct))
                return Result.Invalid("This would create a circular prerequisite chain.");

            db.CourseRequisites.Add(new CourseRequisite { CourseId = courseId, RequiredCourseId = request.RequiredCourseId, Type = request.Type });
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<Result> RemoveRequisiteAsync(int courseId, int requiredCourseId, CancellationToken ct = default)
        {
            var requisite = await db.CourseRequisites.FindAsync(new object[] { courseId, requiredCourseId }, ct);
            if (requisite == null)
                return Result.NotFound("Requisite not found.");

            db.CourseRequisites.Remove(requisite);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        /// <summary>True when <paramref name="requiredCourseId"/> already (directly or indirectly) requires <paramref name="courseId"/>.</summary>
        private async Task<bool> CreatesCycleAsync(int courseId, int requiredCourseId, CancellationToken ct)
        {
            var edges = await db.CourseRequisites.AsNoTracking().Select(r => new { r.CourseId, r.RequiredCourseId }).ToListAsync(ct);
            var graph = edges.GroupBy(e => e.CourseId).ToDictionary(g => g.Key, g => g.Select(e => e.RequiredCourseId).ToList());

            var stack = new Stack<int>(new[] { requiredCourseId });
            var seen = new HashSet<int>();
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if (current == courseId)
                    return true;
                if (!seen.Add(current) || !graph.TryGetValue(current, out var next))
                    continue;
                foreach (var n in next)
                    stack.Push(n);
            }
            return false;
        }
        #endregion

        private static string Normalize(string code) => code.Trim().ToUpperInvariant();
    }
}
