using CHS.DAL.Entities;
using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    public sealed record StudentDto(int Id, string StudentNumber, string FullName, string Email, string? Phone,
        int ProgramId, string ProgramName, int? AdvisorId, string? AdvisorName, int AdmissionYear, StudentStatus Status,
        decimal CumulativeGpa, int EarnedCreditHours, AcademicStanding Standing, int Level, int WarningCount,
        SecondaryTrack SecondaryTrack = SecondaryTrack.Mathematics, bool IsAuditor = false, int ProgramChanges = 0, string Rating = "",
        bool FailedAtPreviousInstitution = false);

    /// <summary>Full record including sensitive fields; only for the student and staff.</summary>
    public sealed record StudentDetailsDto(StudentDto Summary, string? NationalId, DateOnly? DateOfBirth, bool HasActiveHolds);

    public sealed class StudentRequest
    {
        [Required, StringLength(20, MinimumLength = 3)] public string StudentNumber { get; set; } = string.Empty;
        [Required, StringLength(200, MinimumLength = 2)] public string FullName { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
        [StringLength(30)] public string? NationalId { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        [Phone, StringLength(30)] public string? Phone { get; set; }
        [Range(1, int.MaxValue)] public int ProgramId { get; set; }
        [Range(1, int.MaxValue)] public int? AdvisorId { get; set; }
        [Range(2000, 2100)] public int AdmissionYear { get; set; }
        [EnumDataType(typeof(StudentStatus))] public StudentStatus Status { get; set; } = StudentStatus.Active;

        /// <summary>The student's secondary-school track (bylaw art. 2).</summary>
        [EnumDataType(typeof(SecondaryTrack))] public SecondaryTrack SecondaryTrack { get; set; } = SecondaryTrack.Mathematics;

        /// <summary>An auditing student takes courses without working toward the degree (bylaw art. 1).</summary>
        public bool IsAuditor { get; set; }

        /// <summary>Failed or was barred from a course at the college the student transferred from: no honours (bylaw art. 12).</summary>
        public bool FailedAtPreviousInstitution { get; set; }
    }

    public sealed class StudentQuery
    {
        public string? Search { get; set; }
        public int? ProgramId { get; set; }
        public int? AdvisorId { get; set; }
        public StudentStatus? Status { get; set; }
        public AcademicStanding? Standing { get; set; }
    }

    public sealed record InstructorDto(int Id, string FullName, string Email, InstructorRank Rank, int DepartmentId, string DepartmentName);

    public sealed class InstructorRequest
    {
        [Required, StringLength(200, MinimumLength = 2)] public string FullName { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
        [EnumDataType(typeof(InstructorRank))] public InstructorRank Rank { get; set; }
        [Range(1, int.MaxValue)] public int DepartmentId { get; set; }
    }

    public sealed record HoldDto(int Id, int StudentId, HoldType Type, string Reason, bool BlocksRegistration,
        DateTimeOffset PlacedAt, string? PlacedBy, DateTimeOffset? ReleasedAt, string? ReleasedBy);

    public sealed class HoldRequest
    {
        [EnumDataType(typeof(HoldType))] public HoldType Type { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
        public bool BlocksRegistration { get; set; } = true;
    }

    public sealed record ImportRowError(int Row, string Message);

    public sealed record ImportResult(int Created, int Updated, int Failed, IReadOnlyList<ImportRowError> Errors);
}
