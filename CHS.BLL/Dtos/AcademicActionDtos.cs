using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    /// <summary>A withdrawal after the deadline (bylaw art. 14b): W when the board accepts the excuse, otherwise F.</summary>
    public sealed class LateWithdrawalRequest
    {
        public bool ExcuseAccepted { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    /// <summary>Withdrawing from every course of a semester (bylaw art. 14c): W with an accepted excuse, otherwise F in all.</summary>
    public sealed class SemesterWithdrawalRequest
    {
        [Range(1, int.MaxValue)] public int SemesterId { get; set; }
        public bool ExcuseAccepted { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    public sealed class BoardDecisionRequest
    {
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    public sealed class PrerequisiteWaiverRequest
    {
        [Range(1, int.MaxValue)] public int CourseId { get; set; }
        [Range(1, int.MaxValue)] public int RequiredCourseId { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    public sealed record PrerequisiteWaiverDto(int Id, int StudentId, int CourseId, string CourseCode, int RequiredCourseId,
        string RequiredCourseCode, string Reason, DateTimeOffset GrantedAt, string? GrantedBy);

    public sealed class SuspensionRequest
    {
        [Range(1, int.MaxValue)] public int SemesterId { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }

    public sealed record SuspensionDto(int Id, int StudentId, int SemesterId, string SemesterName, string Reason,
        DateTimeOffset ApprovedAt, string? ApprovedBy);

    /// <summary>The board's final chance for a student facing dismissal who has passed 80% of the hours (bylaw art. 20).</summary>
    public sealed class FinalChanceRequest
    {
        /// <summary>The first of the two regular semesters of the chance.</summary>
        [Range(1, int.MaxValue)] public int SemesterId { get; set; }
        [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    }
}
