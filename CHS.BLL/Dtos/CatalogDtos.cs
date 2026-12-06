using CHS.DAL.Entities;
using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    public sealed record FacultyDto(int Id, string Code, string Name);

    public sealed class FacultyRequest
    {
        [Required, StringLength(10, MinimumLength = 1)] public string Code { get; set; } = string.Empty;
        [Required, StringLength(200, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
    }

    public sealed record DepartmentDto(int Id, string Code, string Name, int FacultyId, string FacultyName, int? HeadInstructorId, string? HeadInstructorName);

    public sealed class DepartmentRequest
    {
        [Required, StringLength(10, MinimumLength = 1)] public string Code { get; set; } = string.Empty;
        [Required, StringLength(200, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
        [Range(1, int.MaxValue)] public int FacultyId { get; set; }
        [Range(1, int.MaxValue)] public int? HeadInstructorId { get; set; }
    }

    public sealed record ProgramDto(int Id, string Code, string Name, int DepartmentId, string DepartmentName,
        int RequiredCreditHours, int RequiredElectiveHours, decimal MinimumGraduationGpa,
        int? ScienceTrackMathCourseId = null, string? ScienceTrackMathCourseCode = null);

    public sealed class ProgramRequest
    {
        [Required, StringLength(20, MinimumLength = 1)] public string Code { get; set; } = string.Empty;
        [Required, StringLength(200, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
        [Range(1, int.MaxValue)] public int DepartmentId { get; set; }
        [Range(1, 400)] public int RequiredCreditHours { get; set; }
        [Range(0, 400)] public int RequiredElectiveHours { get; set; }
        [Range(typeof(decimal), "0", "4")] public decimal MinimumGraduationGpa { get; set; } = 2.0m;

        /// <summary>Bylaw art. 2: the "Math 2" course students from the science track must pass before level 2 courses.</summary>
        [Range(1, int.MaxValue)] public int? ScienceTrackMathCourseId { get; set; }
    }

    public sealed record StudyPlanCourseDto(int CourseId, string CourseCode, string CourseTitle, int CreditHours, CourseCategory Category, int RecommendedLevel);

    public sealed class StudyPlanCourseRequest
    {
        [Range(1, int.MaxValue)] public int CourseId { get; set; }
        [EnumDataType(typeof(CourseCategory))] public CourseCategory Category { get; set; } = CourseCategory.Mandatory;
        [Range(1, 7)] public int RecommendedLevel { get; set; } = 1;
    }

    public sealed record RequisiteDto(int CourseId, string CourseCode, string CourseTitle, RequisiteType Type);

    public sealed record CourseDto(int Id, string Code, string Title, string? Description, int CreditHours, bool IsActive,
        bool HasPracticalExam, int DepartmentId, string DepartmentName, IReadOnlyList<RequisiteDto> Requisites,
        bool IsPassFail = false, int? MinimumEarnedHours = null);

    public sealed class CourseRequest
    {
        [Required, StringLength(10, MinimumLength = 2)] public string Code { get; set; } = string.Empty;
        [Required, StringLength(200, MinimumLength = 2)] public string Title { get; set; } = string.Empty;
        [StringLength(2000)] public string? Description { get; set; }
        [Range(0, 12)] public int CreditHours { get; set; }
        [Range(1, int.MaxValue)] public int DepartmentId { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>A practical course: coursework is midterm 20 + practical exam 10 + continuous assessment 10.</summary>
        public bool HasPracticalExam { get; set; }

        /// <summary>Graded pass/fail (P or NP), outside the GPA and the hours passed, e.g. summer training (art. 21).</summary>
        public bool IsPassFail { get; set; }

        /// <summary>Hours the student must have passed before registering, e.g. 66 for summer training, 70% for the project (arts. 21, 22).</summary>
        [Range(0, 400)] public int? MinimumEarnedHours { get; set; }
    }

    public sealed class RequisiteRequest
    {
        [Range(1, int.MaxValue)] public int RequiredCourseId { get; set; }
        [EnumDataType(typeof(RequisiteType))] public RequisiteType Type { get; set; } = RequisiteType.Prerequisite;
    }

    public sealed class CourseQuery
    {
        public string? Search { get; set; }
        public int? DepartmentId { get; set; }
        public bool? IsActive { get; set; }
    }
}
