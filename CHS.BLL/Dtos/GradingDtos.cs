using CHS.BLL.Policies;
using CHS.DAL.Entities;
using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    /// <summary>
    /// One student's marks. AbsenceExcused: barred, but the board accepted the excuse, so the grade is I.
    /// GradeCap: the highest letter this retake can earn (B+, C+, D+ or B), or null.
    /// MissedFinalExcused: the board accepted an excuse for missing the final, so the grade is I until the make-up final,
    /// which must be sat by IncompleteDeadline (bylaw art. 17).
    /// </summary>
    public sealed record GradeEntryDto(int EnrollmentId, int StudentId, string StudentNumber, string StudentName,
        decimal? Midterm, decimal? Coursework, decimal? PracticalExam, decimal? Final, decimal? Total,
        string? Letter, decimal? GradePoints, int Absences, bool ExamBarred, bool AbsenceExcused, string? GradeCap,
        bool MissedFinalExcused, DateOnly? IncompleteDeadline);

    /// <summary>Most marks for each part of a course (bylaw art. 27).</summary>
    public sealed record GradeLimitsDto(decimal Midterm, decimal Coursework, decimal? PracticalExam, decimal Final)
    {
        public static GradeLimitsDto For(bool hasPracticalExam) => new(GradingPolicy.MaxMidterm,
            GradingPolicy.MaxCoursework(hasPracticalExam), hasPracticalExam ? GradingPolicy.MaxPracticalExam : null, GradingPolicy.MaxFinal);
    }

    public sealed record GradeSheetDto(int SectionId, string CourseCode, string CourseTitle, string SectionCode,
        string SemesterName, GradeStatus Status, bool HasPracticalExam, bool IsPassFail, GradeLimitsDto Limits, IReadOnlyList<GradeEntryDto> Entries);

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

    /// <summary>
    /// One semester of the transcript. Rating: the overall rating from the cumulative GPA (bylaw art. 28).
    /// NotRegistered: the student didn't register and got an academic warning for it (art. 11).
    /// </summary>
    public sealed record TranscriptSemesterDto(int SemesterId, string SemesterName, IReadOnlyList<TranscriptCourseDto> Courses,
        decimal SemesterGpa, decimal CumulativeGpa, int EarnedHours, AcademicStanding Standing, string Rating, bool NotRegistered);

    /// <summary>A course credited from another institute or bylaw (art. 2-3); it counts as passed but not in the GPA.</summary>
    public sealed record TransferCreditDto(int Id, int CourseId, string CourseCode, string CourseTitle, int CreditHours,
        string Institution, string OriginalCourse, decimal Mark, string Letter, string Reason, DateTimeOffset ApprovedAt, string? ApprovedBy,
        bool FromSemesterSystem = false);

    public sealed record TranscriptDto(int StudentId, string StudentNumber, string StudentName, string ProgramName,
        IReadOnlyList<TranscriptSemesterDto> Semesters, decimal CumulativeGpa, int EarnedCreditHours, AcademicStanding Standing,
        string Rating, IReadOnlyList<TransferCreditDto> TransferCredits);

    /// <summary>Status: Passed, Transferred, PendingPrerequisite, InProgress, Failed or NotTaken.</summary>
    public sealed record AuditCourseDto(string CourseCode, string CourseTitle, int CreditHours, CourseCategory Category,
        int RecommendedLevel, string Status, string? Letter, int? RecommendedSemester = null, string? RequirementGroup = null);

    /// <summary>One part of the program's hours (e.g. "Humanities", 12 hours) and the hours of it passed so far.</summary>
    public sealed record RequirementGroupAuditDto(string Name, int RequiredHours, int EarnedHours, bool Completed);

    /// <summary>
    /// The degree audit. Besides hours, GPA and courses: regular semesters studied (at least 7) and since admission
    /// (at most 20, suspensions not counted), the overall rating, and whether the student qualifies for honours (art. 12).
    /// </summary>
    public sealed record DegreeAuditDto(int StudentId, string ProgramName, int RequiredCreditHours, int EarnedCreditHours,
        int RequiredElectiveHours, int EarnedElectiveHours, decimal CumulativeGpa, decimal MinimumGraduationGpa,
        IReadOnlyList<AuditCourseDto> MandatoryCourses, IReadOnlyList<AuditCourseDto> ElectiveCourses,
        bool EligibleToGraduate, IReadOnlyList<string> OutstandingRequirements,
        int RegularSemestersStudied, int MinimumRegularSemesters, int RegularSemestersElapsed, int MaximumRegularSemesters,
        string Rating, bool HonoursEligible, IReadOnlyList<string> HonoursNotes,
        IReadOnlyList<RequirementGroupAuditDto>? RequirementGroups = null);

    public sealed record AuditEntryDto(long Id, string EntityName, string EntityKey, string Action, string Changes,
        string? UserName, string? Reason, DateTimeOffset Timestamp);

    internal static class LetterDisplay
    {
        public static string? Of(LetterGrade? letter) => letter is null ? null : GradingPolicy.Display(letter);
    }
}
