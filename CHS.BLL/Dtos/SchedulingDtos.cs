using CHS.DAL.Entities;
using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    public sealed record SemesterDto(int Id, string Name, Term Term, int Year, DateOnly StartDate, DateOnly EndDate,
        DateOnly RegistrationStart, DateOnly RegistrationEnd, DateOnly AddDropDeadline, DateOnly WithdrawDeadline);

    public sealed class SemesterRequest : IValidatableObject
    {
        [Required, StringLength(50, MinimumLength = 3)] public string Name { get; set; } = string.Empty;
        [EnumDataType(typeof(Term))] public Term Term { get; set; }
        [Range(2000, 2100)] public int Year { get; set; }
        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }
        public DateOnly RegistrationStart { get; set; }
        public DateOnly RegistrationEnd { get; set; }
        public DateOnly AddDropDeadline { get; set; }
        public DateOnly WithdrawDeadline { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (EndDate <= StartDate)
                yield return new ValidationResult("EndDate must be after StartDate.", new[] { nameof(EndDate) });
            if (RegistrationEnd < RegistrationStart)
                yield return new ValidationResult("RegistrationEnd must not be before RegistrationStart.", new[] { nameof(RegistrationEnd) });
            if (AddDropDeadline < RegistrationStart)
                yield return new ValidationResult("AddDropDeadline must not be before RegistrationStart.", new[] { nameof(AddDropDeadline) });
            if (WithdrawDeadline < AddDropDeadline)
                yield return new ValidationResult("WithdrawDeadline must not be before AddDropDeadline.", new[] { nameof(WithdrawDeadline) });
            if (WithdrawDeadline > EndDate)
                yield return new ValidationResult("WithdrawDeadline must not be after EndDate.", new[] { nameof(WithdrawDeadline) });
            foreach (var problem in CHS.BLL.Policies.CalendarPolicy.Problems(Term, StartDate, EndDate, RegistrationStart, AddDropDeadline, WithdrawDeadline))
                yield return new ValidationResult(problem, new[] { nameof(StartDate) });
        }
    }

    public sealed record RoomDto(int Id, string Name, string? Building, int Capacity, MeetingType Type);

    public sealed class RoomRequest
    {
        [Required, StringLength(50, MinimumLength = 1)] public string Name { get; set; } = string.Empty;
        [StringLength(100)] public string? Building { get; set; }
        [Range(1, 2000)] public int Capacity { get; set; }
        [EnumDataType(typeof(MeetingType))] public MeetingType Type { get; set; } = MeetingType.Lecture;
    }

    public sealed record MeetingDto(int Id, MeetingType Type, DayOfWeek Day, TimeOnly StartTime, TimeOnly EndTime,
        int RoomId, string RoomName, int InstructorId, string InstructorName);

    public sealed record SectionDto(int Id, int CourseId, string CourseCode, string CourseTitle, int CreditHours,
        int SemesterId, string SemesterName, string Code, int Capacity, int EnrolledCount, int WaitlistCount,
        GradeStatus GradeStatus, IReadOnlyList<MeetingDto> Meetings,
        int MinimumEnrollment = 0, bool IsCancelled = false, DeliveryMode DeliveryMode = DeliveryMode.FaceToFace, int? FaceToFacePercent = null,
        DateTimeOffset? FinalExamAt = null, bool FinalExamOnline = false)
    {
        /// <summary>Fewer students than the minimum to open the section (bylaw art. 8).</summary>
        public bool BelowMinimum => !IsCancelled && MinimumEnrollment > 0 && EnrolledCount < MinimumEnrollment;
    }

    /// <summary>Bylaw arts. 7, 8 and 26: minimum students, hybrid teaching (60–70% face to face) and the final exam (2 hours).</summary>
    public abstract class SectionSettings : IValidatableObject
    {
        [Range(0, 2000)] public int MinimumEnrollment { get; set; }
        [EnumDataType(typeof(DeliveryMode))] public DeliveryMode DeliveryMode { get; set; } = DeliveryMode.FaceToFace;
        public int? FaceToFacePercent { get; set; }
        public DateTimeOffset? FinalExamAt { get; set; }
        public bool FinalExamOnline { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (DeliveryMode == DeliveryMode.Hybrid &&
                (FaceToFacePercent is not int p || p < CHS.BLL.Policies.TeachingPolicy.MinimumFaceToFacePercent || p > CHS.BLL.Policies.TeachingPolicy.MaximumFaceToFacePercent))
                yield return new ValidationResult(
                    $"A hybrid section is taught {CHS.BLL.Policies.TeachingPolicy.MinimumFaceToFacePercent}–{CHS.BLL.Policies.TeachingPolicy.MaximumFaceToFacePercent}% face to face.",
                    new[] { nameof(FaceToFacePercent) });
        }
    }

    public sealed class SectionRequest : SectionSettings
    {
        [Range(1, int.MaxValue)] public int CourseId { get; set; }
        [Range(1, int.MaxValue)] public int SemesterId { get; set; }
        [Required, StringLength(10, MinimumLength = 1)] public string Code { get; set; } = string.Empty;
        [Range(1, 2000)] public int Capacity { get; set; }
    }

    public sealed class SectionUpdateRequest : SectionSettings
    {
        [Required, StringLength(10, MinimumLength = 1)] public string Code { get; set; } = string.Empty;
        [Range(1, 2000)] public int Capacity { get; set; }
    }

    public sealed class MeetingRequest : IValidatableObject
    {
        [EnumDataType(typeof(MeetingType))] public MeetingType Type { get; set; } = MeetingType.Lecture;
        [EnumDataType(typeof(DayOfWeek))] public DayOfWeek Day { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        [Range(1, int.MaxValue)] public int RoomId { get; set; }
        [Range(1, int.MaxValue)] public int InstructorId { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (EndTime <= StartTime)
                yield return new ValidationResult("EndTime must be after StartTime.", new[] { nameof(EndTime) });
        }
    }

    public sealed class SectionQuery
    {
        public int? SemesterId { get; set; }
        public int? CourseId { get; set; }
        public int? InstructorId { get; set; }
        public string? Search { get; set; }
    }

    public sealed record TimetableEntryDto(int SectionId, string CourseCode, string CourseTitle, string SectionCode,
        MeetingType Type, DayOfWeek Day, TimeOnly StartTime, TimeOnly EndTime, string RoomName, string InstructorName);
}
