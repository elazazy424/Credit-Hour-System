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

        // Grade components. Midterm 20, final 60; continuous assessment 20 (theory course) or 10 plus a practical exam of 10.
        public decimal? Midterm { get; set; }

        /// <summary>Continuous assessment: short assignments, mini projects, lab work and participation.</summary>
        public decimal? Coursework { get; set; }

        /// <summary>Practical exam, only in courses with <see cref="Course.HasPracticalExam"/>.</summary>
        public decimal? PracticalExam { get; set; }
        public decimal? Final { get; set; }
        public decimal? Total { get; set; }
        public LetterGrade? Letter { get; set; }
        public decimal? GradePoints { get; set; }

        /// <summary>Barred from the final exam because of absences.</summary>
        public bool ExamBarred { get; set; }

        /// <summary>The board accepted the barred student's excuse: the course is recorded as Incomplete (I), not F.</summary>
        public bool AbsenceExcused { get; set; }

        /// <summary>
        /// The board accepted an excuse for missing the final exam (bylaw art. 17): the grade is I until the student sits
        /// the make-up final by <see cref="IncompleteDeadline"/>; after that it becomes W.
        /// </summary>
        public bool MissedFinalExcused { get; set; }

        /// <summary>Last day to sit the make-up final: the end of the next academic year.</summary>
        public DateOnly? IncompleteDeadline { get; set; }

        /// <summary>
        /// Highest letter this attempt can earn, set at registration from the student's history: B+, C+ then D+ when
        /// retaking a failed course, B when a student below 2.0 retakes a low pass. Null for no cap.
        /// </summary>
        public LetterGrade? GradeCap { get; set; }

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

        /// <summary>The student's level (1-4) at the start of the semester, from the hours passed before it.</summary>
        public int Level { get; set; }

        /// <summary>An academic warning was given for this semester.</summary>
        public bool Warned { get; set; }

        /// <summary>The warning was for not registering (bylaw art. 11), not for the GPA.</summary>
        public bool NotRegistered { get; set; }
    }

    /// <summary>
    /// Credit for a course passed at another institute or under an older bylaw, after the academic clearing (bylaw art. 2-3).
    /// It counts as passed (hours, level, prerequisites) but not in the GPA.
    /// </summary>
    public class TransferCredit
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        /// <summary>The course of this program it counts as.</summary>
        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public string Institution { get; set; } = string.Empty;
        public string OriginalCourse { get; set; } = string.Empty;

        /// <summary>Percentage earned there, converted with the bylaw scale (art. 12, or table 2 for the semester system).</summary>
        public decimal Mark { get; set; }
        public LetterGrade Letter { get; set; }

        /// <summary>
        /// Passed under the semester (annual) system, so the mark converts with the equivalence table for transfers from that
        /// system (bylaw art. 2, table 2: 50% is the lowest pass) instead of the credit-hours scale.
        /// </summary>
        public bool FromSemesterSystem { get; set; }

        public string Reason { get; set; } = string.Empty;
        public DateTimeOffset ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
    }

    /// <summary>
    /// Bylaw art. 11: the student didn't register in the first two weeks of a regular semester, asked for no suspension
    /// and gave no accepted excuse. They can't register that semester and get an academic warning.
    /// </summary>
    public class NonRegistrationWarning
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int SemesterId { get; set; }
        public Semester? Semester { get; set; }

        public DateTimeOffset IssuedAt { get; set; }
        public string? IssuedBy { get; set; }
    }

    /// <summary>The board allowed a student fewer than the minimum 9 hours in a semester (bylaw art. 13).</summary>
    public class MinimumLoadException
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int SemesterId { get; set; }
        public Semester? Semester { get; set; }

        public string Reason { get; set; } = string.Empty;
        public DateTimeOffset ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
    }

    /// <summary>
    /// The board allowed a student to take a course together with a prerequisite they failed (bylaw art. 16).
    /// The course's pass is held until the prerequisite is passed.
    /// </summary>
    public class PrerequisiteWaiver
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public int RequiredCourseId { get; set; }
        public Course? RequiredCourse { get; set; }

        public string Reason { get; set; } = string.Empty;
        public DateTimeOffset GrantedAt { get; set; }
        public string? GrantedBy { get; set; }
    }

    /// <summary>The board suspended a student's enrollment for a semester (bylaw art. 10: at most 4 semesters).</summary>
    public class StudentSuspension
    {
        public int Id { get; set; }

        public int StudentId { get; set; }
        public Student? Student { get; set; }

        public int SemesterId { get; set; }
        public Semester? Semester { get; set; }

        public string Reason { get; set; } = string.Empty;
        public DateTimeOffset ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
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
