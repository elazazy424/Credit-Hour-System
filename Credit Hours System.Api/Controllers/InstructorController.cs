using CHS.BLL.Common;
using CHS.BLL.InstructorDtos;
using CHS.BLL.Interfaces;
using Credit_Hours_System.Api.Authorization;
using Credit_Hours_System.Api.Dtos.InstructorDtos;
using Credit_Hours_System.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Credit_Hours_System.Api.Controllers
{
    /// <summary>
    /// Instructor endpoints. An instructor can only see their own timetable and courses, and only
    /// read or change grades/absences for course groups they teach. Admins can act for anyone.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class InstructorController : ControllerBase
    {
        private readonly IInstructorRepository instructorRepository;

        public InstructorController(IInstructorRepository instructorRepository)
        {
            this.instructorRepository = instructorRepository;
        }

        #region Get Semesters
        [HttpGet("GetSemesters")]
        public async Task<ActionResult<IEnumerable<SemesterTitlesDto>>> GetSemesters()
        {
            var semesters = await instructorRepository.GetSemesters();
            return Ok(semesters.Select(semester => new SemesterTitlesDto { Title = semester.SemesterTitle }));
        }
        #endregion

        #region Get Courses
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpGet("GetInstructorCourses/{id:int}")]
        public async Task<ActionResult<IEnumerable<CourseCodeAndCourseNameDto>>> GetInstructorCourses(int id)
        {
            if (!User.CanAccessInstructor(id)) return Forbid();
            var courses = await instructorRepository.GetInstructorCourses(id);
            return Ok(courses.Select(course => new CourseCodeAndCourseNameDto
            {
                CourseCode = course.CourseCode,
                CourseTitle = course.CourseTitle
            }));
        }
        #endregion

        #region get groups
        [HttpGet("GetGroups")]
        public async Task<ActionResult<IEnumerable<CourseGroupDto>>> GetGroups()
        {
            var groups = await instructorRepository.GetGroups();
            return Ok(groups.Select(group => new CourseGroupDto { Group = group }));
        }
        #endregion

        #region Get Instructor Time Table
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpGet("GetInstructorTimeTable/{id:int}")]
        public async Task<ActionResult<List<TimeTableDto>>> GetInstructorTimeTable(int id)
        {
            if (!User.CanAccessInstructor(id)) return Forbid();
            return Ok(await instructorRepository.GetInstructorTimeTable(id));
        }
        #endregion

        #region Get Grades
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpGet("Grades")]
        public async Task<ActionResult<IEnumerable<EvaluateDto>>> Grades([FromQuery] CourseGroupQuery query)
        {
            if (!await CanManage(query)) return Forbid();
            return Ok(await instructorRepository.Grades(query.CourseCode, query.SemesterTitle, query.Group));
        }
        #endregion

        #region Post Grades
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpPost("PostGrades")]
        public async Task<ActionResult<string>> PostGrades(IEnumerable<EvaluatePostDto> evaluatePostDtos, [FromQuery] CourseGroupQuery query)
        {
            if (!await CanManage(query)) return Forbid();
            var result = await instructorRepository.PostGrades(evaluatePostDtos, query.CourseCode, query.SemesterTitle, query.Group);
            return result.ToActionResult(this);
        }
        #endregion

        #region get absences
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpGet("GetAbsences")]
        public async Task<ActionResult<IEnumerable<AbsenceDto>>> GetAbsences([FromQuery] CourseGroupQuery query)
        {
            if (!await CanManage(query)) return Forbid();
            return Ok(await instructorRepository.GetAbsences(query.CourseCode, query.SemesterTitle, query.Group));
        }
        #endregion

        #region Post Absences
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpPost("PostAbsences")]
        public async Task<ActionResult<string>> PostAbsences(IEnumerable<AbsencePostDto> absencePostDtos, [FromQuery] CourseGroupQuery query)
        {
            if (!await CanManage(query)) return Forbid();
            var result = await instructorRepository.PostAbsences(absencePostDtos, query.CourseCode, query.SemesterTitle, query.Group);
            return result.ToActionResult(this);
        }
        #endregion

        #region get evaluation sheet
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpGet("GetEvaluationSheet")]
        public async Task<ActionResult<IEnumerable<EvaluateDto>>> GetEvaluationSheet([FromQuery] CourseGroupQuery query)
        {
            if (!await CanManage(query)) return Forbid();
            return Ok(await instructorRepository.Grades(query.CourseCode, query.SemesterTitle, query.Group));
        }
        #endregion

        #region Get Students In Course Group
        [Authorize(Roles = AppRoles.InstructorOrAdmin)]
        [HttpGet("GetStudentsInCourseGroup")]
        public async Task<ActionResult<IEnumerable<StudentDto>>> GetStudentsInCourseGroup([FromQuery] CourseGroupQuery query)
        {
            if (!await CanManage(query)) return Forbid();
            var students = await instructorRepository.GetStudentsInCourseGroup(query.CourseCode, query.SemesterTitle, query.Group);
            return Ok(students.Select(student => new StudentDto
            {
                Id = student.Id,
                StudentName = student.Name,
                StudentEmail = student.Email,
            }));
        }
        #endregion

        private async Task<bool> CanManage(CourseGroupQuery query)
        {
            if (User.IsAdmin())
                return true;

            var instructorId = User.GetInstructorId();
            return instructorId.HasValue &&
                   await instructorRepository.TeachesCourseGroup(instructorId.Value, query.CourseCode, query.SemesterTitle, query.Group);
        }
    }
}
