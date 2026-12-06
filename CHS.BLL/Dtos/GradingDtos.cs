using CHS.BLL.Policies;
using CHS.DAL.Entities;
using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    /// <summary>
    /// One student's marks. AbsenceExcused: barred, but the board accepted the excuse, so the grade is I.
    /// GradeCap: the highest letter this retake can earn (B+, C+, D+ or B), or null.
    /// </summary>
    public sealed record GradeEntryDto(int EnrollmentId, int StudentId, string StudentNumber, string StudentName,
        decimal? Midterm, decimal? Coursework, decimal? PracticalExam, decimal? Final, decimal? Total,
        string? Letter, decimal? GradePoints, int Absences, bool ExamBarred, bool AbsenceExcused, string? GradeCap);

    /// <summary>Most marks for each part of a course (bylaw art. 27).</summary>
    public sealed record GradeLimitsDto(decimal Midterm, decimal Coursework, decimal? PracticalExam, decimal Final)
    {
        public static GradeLimitsDto For(bool hasPracticalExam) => new(GradingPolicy.MaxMidterm,
            GradingPolicy.MaxCoursework(hasPracticalExam), hasPracticalExam ? GradingPolicy.MaxPracticalExam : null, GradingPolicy.MaxFinal);
    }

    public sealed record GradeSheetDto(int SectionId, string CourseCode, string CourseTitle, string SectionCode,
        string SemesterName, GradeStatus Status, bool HasPracticalExam, GradeLimitsDto Limits, IReadOnlyList<GradeEntryDto> Entries);

    /// <summary>Marks for one student. The course decides the limits: see <see cref="GradeLimitsDto"/>.</summary>
    public sealed class GradeInput
    {
        [Range(1, int.MaxValue)] public int EnrollmentId { get; set; }
        [Range(typeof(decimal), "0", "20")] public decimal? Midterm { get; set; }
        [Range(typeof(decimal), "0", "20")] public decimal? Coursework { get; set; }
        [Range(typeof(decimal), "0", "10")] public decimal? PracticalExam { get; set; }
        [Range(typeof(decimal), "0", "60")] public decimal? Final { get; set; }
    }

    public sealed class SaveGradesRequest
    {
        [Required, MinLength(1)] public List<GradeInput> Grades { get; set; } = new();
    }

    public sealed class GradeCorrectionRequest
    {
        [Range(typeof(decimal), "0", "20")] public decimal Midterm { get; set; }
        [Range(typeof(decimal), "0", "20")] public decimal Coursework { get; set; }

        /// <summary>Only for a course with a practical exam.</summary>
        [Range(typeof(decimal), "0", "10")] public decimal? PracticalExam { get; set; }

        [Range(typeof(decimal), "0", "60")] public decimal Final { get; set; }

        /// <summary>Why the published grade is being changed (kept in the audit log).</summary>
        [Required, StringLength(500, MinimumLength = 10)] public string Reason { get; set; } = string.Empty;
    }

    public sealed class ReturnGradesRequest
    {
        [Required, StringLength(500, MinimumLength = 3)] public string Comment { get; set; } = string.Empty;
    }

    public sealed class RecordAbsencesRequest
    {
        [Range(1, 30)] public int Week { get; set; }

        /// <summary>Enrollments absent in that week.</summary>
        [Required] public List<int> AbsentEnrollmentIds { get; set; } = new();
    }

    public sealed record AttendanceEntryDto(int EnrollmentId, int StudentId, string StudentName, IReadOnlyList<int> AbsentWeeks,
        decimal AbsencePercent, bool ExamBarred);

    public sealed record TranscriptCourseDto(string CourseCode, string CourseTitle, int CreditHours, string? Letter,
        decimal? GradePoints, bool IsRetake, bool CountsInGpa);

    public sealed record TranscriptSemesterDto(int SemesterId, string SemesterName, IReadOnlyList<TranscriptCourseDto> Courses,
        decimal SemesterGpa, decimal CumulativeGpa, int EarnedHours, AcademicStanding Standing);

    public sealed record TranscriptDto(int StudentId, string StudentNumber, string StudentName, string ProgramName,
        IReadOnlyList<TranscriptSemesterDto> Semesters, decimal CumulativeGpa, int EarnedCreditHours, AcademicStanding Standing);

    public sealed record AuditCourseDto(string CourseCode, string CourseTitle, int CreditHours, CourseCategory Category,
        int RecommendedLevel, string Status, string? Letter);

    public sealed record DegreeAuditDto(int StudentId, string ProgramName, int RequiredCreditHours, int EarnedCreditHours,
        int RequiredElectiveHours, int EarnedElectiveHours, decimal CumulativeGpa, decimal MinimumGraduationGpa,
        IReadOnlyList<AuditCourseDto> MandatoryCourses, IReadOnlyList<AuditCourseDto> ElectiveCourses,
        bool EligibleToGraduate, IReadOnlyList<string> OutstandingRequirements);

    public sealed record AuditEntryDto(long Id, string EntityName, string EntityKey, string Action, string Changes,
        string? UserName, string? Reason, DateTimeOffset Timestamp);

    internal static class LetterDisplay
    {
        public static string? Of(LetterGrade? letter) => letter is null ? null : GradingPolicy.Display(letter);
    }
}
