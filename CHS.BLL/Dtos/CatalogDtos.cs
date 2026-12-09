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

    public sealed record StudyPlanCourseDto(int CourseId, string CourseCode, string CourseTitle, int CreditHours, CourseCategory Category, int RecommendedLevel,
        int? RecommendedSemester = null, int? RequirementGroupId = null, string? RequirementGroupName = null);

    public sealed class StudyPlanCourseRequest
    {
        [Range(1, int.MaxValue)] public int CourseId { get; set; }
        [EnumDataType(typeof(CourseCategory))] public CourseCategory Category { get; set; } = CourseCategory.Mandatory;
        [Range(1, 7)] public int RecommendedLevel { get; set; } = 1;

        /// <summary>1 (Fall) or 2 (Spring) of the recommended level; empty for electives taken any time.</summary>
        [Range(1, 2)] public int? RecommendedSemester { get; set; }

        /// <summary>The program's requirement group the course counts toward.</summary>
        [Range(1, int.MaxValue)] public int? RequirementGroupId { get; set; }
    }

    /// <summary>A part of the program's hours; PlannedHours adds up the hours of the plan's courses in it.</summary>
    public sealed record RequirementGroupDto(int Id, int ProgramId, string Name, int RequiredHours, int SortOrder, int PlannedHours);

    public sealed class RequirementGroupRequest
    {
        [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
        [Range(0, 400)] public int RequiredHours { get; set; }
        [Range(0, 100)] public int SortOrder { get; set; }
    }

    public sealed record RequisiteDto(int CourseId, string CourseCode, string CourseTitle, RequisiteType Type);

    public sealed record CourseDto(int Id, string Code, string Title, string? Description, int CreditHours, bool IsActive,
        bool HasPracticalExam, int DepartmentId, string DepartmentName, IReadOnlyList<RequisiteDto> Requisites,
        bool IsPassFail = false, int? MinimumEarnedHours = null, bool IsHumanities = false,
        int? ContinuesCourseId = null, string? ContinuesCourseCode = null,
        int LectureHours = 0, int ExerciseHours = 0, int PracticalHours = 0);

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

        /// <summary>A humanities or social sciences course: 2 credit hours instead of 3 (bylaw arts. 24 and 25).</summary>
        public bool IsHumanities { get; set; }

        /// <summary>The course this one continues in the next regular semester, e.g. Senior Project 1 for Senior Project 2 (art. 22).</summary>
        [Range(1, int.MaxValue)] public int? ContinuesCourseId { get; set; }

        /// <summary>Weekly teaching hours: lectures, exercises (tutorials) and practical (lab).</summary>
        [Range(0, 10)] public int LectureHours { get; set; }
        [Range(0, 10)] public int ExerciseHours { get; set; }
        [Range(0, 10)] public int PracticalHours { get; set; }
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
