namespace CHS.DAL.Entities
{
    /// <summary>A student's place in a section, with their grades for it.</summary>
    public class Enrollment
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int SectionId { get; set; }
        public Section? Section { get; set; }

        public EnrollmentStatus Status { get; set; }
        public bool IsRetake { get; set; }
        public DateTimeOffset RequestedAt { get; set; }
        public DateTimeOffset? DecidedAt { get; set; }
        public string? AdvisorComment { get; set; }

        // Grade components (out of 10 / 10 / 20 / 60)
        public decimal? Midterm { get; set; }
        public decimal? Coursework { get; set; }
        public decimal? PreFinal { get; set; }
        public decimal? Final { get; set; }
        public decimal? Total { get; set; }
        public LetterGrade? Letter { get; set; }
        public decimal? GradePoints { get; set; }

        /// <summary>Barred from the final exam because of absences.</summary>
        public bool ExamBarred { get; set; }

        public byte[]? RowVersion { get; set; }

        public ICollection<AttendanceRecord> Absences { get; set; } = new List<AttendanceRecord>();
    }

    /// <summary>One recorded absence of an enrollment in a week of the semester.</summary>
    public class AttendanceRecord
    {
        public int EnrollmentId { get; set; }
        public Enrollment? Enrollment { get; set; }

        public int Week { get; set; }
        public DateTimeOffset RecordedAt { get; set; }
    }

    public class WaitlistEntry
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int SectionId { get; set; }
        public Section? Section { get; set; }

        public DateTimeOffset JoinedAt { get; set; }
        public WaitlistStatus Status { get; set; } = WaitlistStatus.Waiting;
        public string? Note { get; set; }
    }

    /// <summary>GPA, hours and standing of a student for one semester, saved when grades are published.</summary>
    public class StudentSemesterRecord
    {
        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int SemesterId { get; set; }
        public Semester? Semester { get; set; }

        public decimal SemesterGpa { get; set; }
        public int AttemptedHours { get; set; }
        public int EarnedHours { get; set; }
        public decimal CumulativeGpa { get; set; }
        public AcademicStanding Standing { get; set; }
    }

    /// <summary>A block on the student's account (unpaid fees, discipline, ...).</summary>
    public class Hold
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public HoldType Type { get; set; }
        public string Reason { get; set; } = string.Empty;
        public bool BlocksRegistration { get; set; } = true;

        public DateTimeOffset PlacedAt { get; set; }
        public string? PlacedBy { get; set; }
        public DateTimeOffset? ReleasedAt { get; set; }
        public string? ReleasedBy { get; set; }

        public bool IsActive => ReleasedAt == null;
    }
}
