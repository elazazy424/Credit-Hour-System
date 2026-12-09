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

        /// <summary>Weekly teaching hours: lectures (bylaw arts. 24 and 25: 2 for every course).</summary>
        public int LectureHours { get; set; }

        /// <summary>Weekly exercise (tutorial) hours; 2 of exercises or practical count as 1 credit hour (art. 24).</summary>
        public int ExerciseHours { get; set; }

        /// <summary>Weekly practical (lab) hours.</summary>
        public int PracticalHours { get; set; }

        /// <summary>
        /// Graded pass/fail (P or NP), like the summer training (bylaw art. 21): it is a graduation requirement but earns
        /// no hours and doesn't count in the GPA.
        /// </summary>
        public bool IsPassFail { get; set; }

        /// <summary>
        /// Hours a student must have passed before registering, e.g. 66 for the summer training (art. 21) or 70% of the
        /// graduation hours for the graduation project (art. 22). Null for none.
        /// </summary>
        public int? MinimumEarnedHours { get; set; }

        /// <summary>A humanities or social sciences course: 2 credit hours (bylaw art. 25); other courses have 3 (art. 24).</summary>
        public bool IsHumanities { get; set; }

        /// <summary>
        /// The second part of a course taught over two consecutive regular semesters, e.g. Senior Project 2 after Senior
        /// Project 1 (bylaw art. 22): the part this one continues. It is taken in the regular semester right after that part is passed.
        /// </summary>
        public int? ContinuesCourseId { get; set; }
        public Course? ContinuesCourse { get; set; }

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

        /// <summary>Fewest students needed to teach the section (bylaw art. 8); below it the section can be cancelled.</summary>
        public int MinimumEnrollment { get; set; }

        /// <summary>Cancelled for too few students: its enrollments were dropped and it takes no more.</summary>
        public bool IsCancelled { get; set; }

        public DeliveryMode DeliveryMode { get; set; } = DeliveryMode.FaceToFace;

        /// <summary>Share taught face to face in a hybrid section: 60-70% (bylaw art. 7).</summary>
        public int? FaceToFacePercent { get; set; }

        /// <summary>When the final exam starts; it lasts 2 hours (bylaw art. 26).</summary>
        public DateTimeOffset? FinalExamAt { get; set; }

        /// <summary>The final exam is held online (bylaw art. 7b).</summary>
        public bool FinalExamOnline { get; set; }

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
