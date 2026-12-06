using CHS.DAL.Identity;

namespace CHS.DAL.Entities
{
    public class Student
    {
        public int Id { get; set; }

        /// <summary>University ID printed on the student card.</summary>
        public string StudentNumber { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? NationalId { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? Phone { get; set; }

        public int ProgramId { get; set; }
        public AcademicProgram? Program { get; set; }

        public int? AdvisorId { get; set; }
        public Instructor? Advisor { get; set; }

        public int AdmissionYear { get; set; }
        public StudentStatus Status { get; set; } = StudentStatus.Active;

        /// <summary>Cached values, recalculated when grades are published.</summary>
        public decimal CumulativeGpa { get; set; }
        public int EarnedCreditHours { get; set; }
        public AcademicStanding Standing { get; set; } = AcademicStanding.Good;

        /// <summary>Academic warnings received so far (cached with the GPA).</summary>
        public int WarningCount { get; set; }

        /// <summary>
        /// Set when the institute's board gives a student facing dismissal the final chance (two more regular semesters
        /// and a summer to meet the graduation requirements). The semester the chance starts from.
        /// </summary>
        public int? FinalChanceFromSemesterId { get; set; }
        public Semester? FinalChanceFromSemester { get; set; }

        public AppUser? User { get; set; }

        public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
        public ICollection<Hold> Holds { get; set; } = new List<Hold>();
        public ICollection<StudentSemesterRecord> SemesterRecords { get; set; } = new List<StudentSemesterRecord>();
        public ICollection<PrerequisiteWaiver> PrerequisiteWaivers { get; set; } = new List<PrerequisiteWaiver>();
        public ICollection<StudentSuspension> Suspensions { get; set; } = new List<StudentSuspension>();
    }

    public class Instructor
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public InstructorRank Rank { get; set; }

        public int DepartmentId { get; set; }
        public Department? Department { get; set; }

        public AppUser? User { get; set; }

        public ICollection<SectionMeeting> Meetings { get; set; } = new List<SectionMeeting>();
        public ICollection<Student> Advisees { get; set; } = new List<Student>();
    }
}
