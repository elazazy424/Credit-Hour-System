using CHS.BLL.Common;
using CHS.BLL.Interfaces;
using CHS.BLL.StudentDtos;
using Credit_Hours_System.Api.Authorization;
using Credit_Hours_System.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Credit_Hours_System.Api.Controllers
{
    /// <summary>
    /// Student endpoints. A student can only read or change their own data (the student_id in their token);
    /// admins can act for any student.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = AppRoles.StudentOrAdmin)]
    public class StudentController : ControllerBase
    {
        private readonly IStudentRepository studentRepository;

        public StudentController(IStudentRepository studentRepository)
        {
            this.studentRepository = studentRepository;
        }

        #region Get Student Time Table
        [HttpGet("GetStudentTimeTable/{id:int}")]
        public async Task<ActionResult<List<TimeTableStudentDto>>> GetStudentTimeTable(int id)
        {
            if (!User.CanAccessStudent(id)) return Forbid();
            return Ok(await studentRepository.GetStudentTimeTable(id));
        }
        #endregion

        #region get the courses that are available for the student to enroll
        [HttpGet("GetCoursesBySemesterTitle/{semesterTitle}/{stuId:int}")]
        public async Task<ActionResult<List<CourseDataDto>>> GetCoursesBySemesterTitle(string semesterTitle, int stuId)
        {
            if (!User.CanAccessStudent(stuId)) return Forbid();
            return Ok(await studentRepository.GetCoursesBySemesterTitle(semesterTitle, stuId));
        }
        #endregion

        #region Enroll in a course
        [HttpPost("EnrollInCourse")]
        public async Task<ActionResult<string>> EnrollInCourse(EnrollmentRequestDto enrollmentRequest)
        {
            if (!User.CanAccessStudent(enrollmentRequest.StudentId)) return Forbid();
            var result = await studentRepository.EnrollStudentInCourseGroup(enrollmentRequest);
            return result.ToActionResult(this);
        }
        #endregion

        #region get the Student's Tracker
        [HttpGet("GetStudentTracker/{studentId:int}/{semesterTitle}")]
        public async Task<ActionResult<StudentTrackerDto>> GetStudentTracker(int studentId, string semesterTitle)
        {
            if (!User.CanAccessStudent(studentId)) return Forbid();
            var tracker = await studentRepository.GetStudentTracker(studentId, semesterTitle);
            if (tracker is null)
                return Problem("No tracker found for this semester.", statusCode: StatusCodes.Status404NotFound);
            return Ok(tracker);
        }
        #endregion

        #region get enrolled courses by the student
        [HttpGet("GetEnrolledCourses/{studentId:int}/{semesterTitle}")]
        public async Task<ActionResult<List<EnrolledCoursesDto>>> GetEnrolledCourses(int studentId, string semesterTitle)
        {
            if (!User.CanAccessStudent(studentId)) return Forbid();
            return Ok(await studentRepository.GetEnrolledCourses(studentId, semesterTitle));
        }
        #endregion

        #region withdraw a course that the student is enrolled in
        [HttpDelete("WithdrawCourse/{studentId:int}/{courseCode}/{semesterTitle}")]
        public async Task<ActionResult<string>> WithdrawCourse(int studentId, string courseCode, string semesterTitle)
        {
            if (!User.CanAccessStudent(studentId)) return Forbid();
            var result = await studentRepository.WithdrawCourse(studentId, courseCode, semesterTitle);
            return result.ToActionResult(this);
        }
        #endregion

        #region get the student's results
        [HttpGet("GetStudentResults/{studentId:int}/{semesterTitle}")]
        public async Task<ActionResult<StudentResultsDto>> GetStudentResults(int studentId, string semesterTitle)
        {
            if (!User.CanAccessStudent(studentId)) return Forbid();
            return Ok(await studentRepository.GetStudentResults(studentId, semesterTitle));
        }
        #endregion

        #region Get The student Finished Courses and Unfinished courses for a specific student
        [HttpGet("GetStudentFinishedCoursesAndUnfinishedCourses/{studentId:int}")]
        public async Task<ActionResult<StudentFinishedCoursesDto>> GetStudentFinishedCoursesAndUnfinishedCourses(int studentId)
        {
            if (!User.CanAccessStudent(studentId)) return Forbid();
            return Ok(await studentRepository.GetStudentFinishedCoursesAndUnfinishedCourses(studentId));
        }
        #endregion

        #region get the data of the specific course to re-enroll in it
        [HttpGet("GetCourseDataForReEnrollement/{courseCode}/{semesterTitle}/{studentId:int}")]
        public async Task<ActionResult<List<CourseDataDto>>> GetCourseDataForReEnrollement(string courseCode, string semesterTitle, int studentId)
        {
            if (!User.CanAccessStudent(studentId)) return Forbid();
            var courseData = await studentRepository.GetCourseDataForReEnrollement(courseCode, semesterTitle, studentId);
            if (courseData.Count == 0)
            {
                return Problem("Course not available in this semester.", statusCode: StatusCodes.Status404NotFound);
            }
            return Ok(courseData);
        }
        #endregion

        #region re-enroll in a course
        [HttpPost("ReEnrollInCourse")]
        public async Task<ActionResult<string>> ReEnrollInCourse(EnrollmentRequestDto enrollmentRequestDto)
        {
            if (!User.CanAccessStudent(enrollmentRequestDto.StudentId)) return Forbid();
            var result = await studentRepository.ReEnrollInCourse(enrollmentRequestDto);
            return result.ToActionResult(this);
        }
        #endregion
    }
}
