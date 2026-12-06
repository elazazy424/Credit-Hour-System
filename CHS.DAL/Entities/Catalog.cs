namespace CHS.DAL.Entities
{
    public class Course
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int CreditHours { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// A practical (lab) course has a practical exam. Its 40 coursework marks are midterm 20 + practical exam 10 +
        /// continuous assessment 10; a theory course has midterm 20 + continuous assessment 20.
        /// </summary>
        public bool HasPracticalExam { get; set; }

        public int DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>Courses this course requires.</summary>
        public ICollection<CourseRequisite> Requisites { get; set; } = new List<CourseRequisite>();
        public ICollection<Section> Sections { get; set; } = new List<Section>();
    }

    /// <summary>One prerequisite or corequisite of a course. A course may have many.</summary>
    public class CourseRequisite
    {
        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public int RequiredCourseId { get; set; }
        public Course? RequiredCourse { get; set; }

        public RequisiteType Type { get; set; } = RequisiteType.Prerequisite;
    }

    public class Semester
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public Term Term { get; set; }
        public int Year { get; set; }

        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }
        public DateOnly RegistrationStart { get; set; }
        public DateOnly RegistrationEnd { get; set; }

        /// <summary>Until this date a student can drop a course with no record.</summary>
        public DateOnly AddDropDeadline { get; set; }

        /// <summary>Until this date a student can withdraw (grade W).</summary>
        public DateOnly WithdrawDeadline { get; set; }

        public ICollection<Section> Sections { get; set; } = new List<Section>();
    }

    public class Room
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Building { get; set; }
        public int Capacity { get; set; }
        public MeetingType Type { get; set; } = MeetingType.Lecture;
    }

    /// <summary>A group of a course in a semester (formerly "CourseGroup").</summary>
    public class Section
    {
        public int Id { get; set; }

        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public int SemesterId { get; set; }
        public Semester? Semester { get; set; }

        /// <summary>Group code, e.g. "A".</summary>
        public string Code { get; set; } = string.Empty;

        public int Capacity { get; set; }

        /// <summary>Seats taken (registered or pending approval). Updated atomically.</summary>
        public int EnrolledCount { get; set; }

        public GradeStatus GradeStatus { get; set; } = GradeStatus.NotEntered;

        public byte[]? RowVersion { get; set; }

        public ICollection<SectionMeeting> Meetings { get; set; } = new List<SectionMeeting>();
        public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
        public ICollection<WaitlistEntry> Waitlist { get; set; } = new List<WaitlistEntry>();
    }

    /// <summary>A weekly class meeting of a section.</summary>
    public class SectionMeeting
    {
        public int Id { get; set; }

        public int SectionId { get; set; }
        public Section? Section { get; set; }

        public MeetingType Type { get; set; } = MeetingType.Lecture;
        public DayOfWeek Day { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }

        public int RoomId { get; set; }
        public Room? Room { get; set; }

        public int InstructorId { get; set; }
        public Instructor? Instructor { get; set; }
    }
}
