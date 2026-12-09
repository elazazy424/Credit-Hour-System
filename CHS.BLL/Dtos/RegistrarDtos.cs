using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    /// <summary>Bylaw art. 17: a student missed a final exam and brought an excuse the board accepted.</summary>
    public sealed class MissedFinalRequest
    {
        public DateOnly ExamDate { get; set; }

        /// <summary>The excuse must come within 2 days of the exam.</summary>
        public DateOnly ExcuseSubmittedOn { get; set; }

        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    /// <summary>The make-up final of an Incomplete (I): counted with the coursework marks from the original semester.</summary>
    public sealed class MakeupFinalRequest
    {
        [Range(0, 60)] public decimal Final { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    public sealed record IncompleteExpiryDto(int Expired);

    public sealed record NonRegistrationWarningDto(int Id, int StudentId, string StudentNumber, string StudentName, int SemesterId,
        string SemesterName, DateTimeOffset IssuedAt, string? IssuedBy);

    public sealed class MinimumLoadExceptionRequest
    {
        [Range(1, int.MaxValue)] public int SemesterId { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    public sealed record MinimumLoadExceptionDto(int Id, int StudentId, int SemesterId, string SemesterName, string Reason,
        DateTimeOffset ApprovedAt, string? ApprovedBy);

    /// <summary>A student holding fewer hours than the minimum of the semester (bylaw art. 13).</summary>
    public sealed record UnderMinimumLoadDto(int StudentId, string StudentNumber, string StudentName, int RegisteredHours, int MinimumHours);

    /// <summary>A course passed at another institute or program, counted after academic clearing (bylaw art. 3).</summary>
    public sealed class TransferCreditRequest
    {
        [Range(1, int.MaxValue)] public int CourseId { get; set; }
        [Required, StringLength(200, MinimumLength = 2)] public string Institution { get; set; } = string.Empty;
        [Required, StringLength(200, MinimumLength = 2)] public string OriginalCourse { get; set; } = string.Empty;
        [Range(0, 100)] public decimal Mark { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;

        /// <summary>Passed under the semester (annual) system: the mark converts with table 2 of art. 2 (50% passes).</summary>
        public bool FromSemesterSystem { get; set; }
    }

    public sealed class CancelSectionRequest
    {
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    /// <summary>One graduate (or student who met the graduation requirements) in the program's ranking (bylaw art. 12).</summary>
    public sealed record RankingEntryDto(int Rank, int StudentId, string StudentNumber, string StudentName, int AdmissionYear,
        decimal CumulativeGpa, int EarnedCreditHours, string Rating, bool Honours, bool Graduated);
}
