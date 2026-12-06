using CHS.DAL.Entities;
using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    public sealed class EnrollRequest
    {
        [Range(1, int.MaxValue)] public int SectionId { get; set; }

        /// <summary>Set to re-take a course already passed, to improve the grade.</summary>
        public bool IsRetake { get; set; }
    }

    public sealed record EnrollmentDto(int Id, int StudentId, string StudentNumber, string StudentName, int SectionId,
        string CourseCode, string CourseTitle, int CreditHours, string SectionCode, int SemesterId, string SemesterName,
        EnrollmentStatus Status, bool IsRetake, DateTimeOffset RequestedAt, string? AdvisorComment, string? LetterGrade);

    /// <summary>A section a student can see when registering, and whether they can enroll in it.</summary>
    public sealed record AvailableSectionDto(SectionDto Section, bool CanEnroll, IReadOnlyList<string> Reasons);

    public sealed record RegistrationSummaryDto(int StudentId, int SemesterId, string SemesterName, int MaximumHours,
        int RegisteredHours, bool RegistrationOpen, IReadOnlyList<string> ActiveHolds, IReadOnlyList<EnrollmentDto> Enrollments,
        int MinimumHours, bool BelowMinimum, bool NotRegisteredWarning);

    public sealed class AdvisorDecisionRequest
    {
        public bool Approve { get; set; }
        [StringLength(500)] public string? Comment { get; set; }
    }

    public sealed record WaitlistEntryDto(int Id, int StudentId, string StudentName, int SectionId, string CourseCode,
        string SectionCode, int Position, WaitlistStatus Status, DateTimeOffset JoinedAt, string? Note);

    /// <summary>The outcome of an enroll request: enrolled (maybe pending approval).</summary>
    public sealed record EnrollOutcomeDto(EnrollmentDto Enrollment, string Message);
}
