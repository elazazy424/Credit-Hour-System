namespace CHS.DAL.Entities
{
    public class Faculty
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        public ICollection<Department> Departments { get; set; } = new List<Department>();
    }

    public class Department
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        public int FacultyId { get; set; }
        public Faculty? Faculty { get; set; }

        /// <summary>The instructor who approves grades for this department's courses.</summary>
        public int? HeadInstructorId { get; set; }
        public Instructor? HeadInstructor { get; set; }

        public ICollection<AcademicProgram> Programs { get; set; } = new List<AcademicProgram>();
        public ICollection<Course> Courses { get; set; } = new List<Course>();
        public ICollection<Instructor> Instructors { get; set; } = new List<Instructor>();
    }

    /// <summary>A degree program (e.g. BSc Computer Science) with its study plan.</summary>
    public class AcademicProgram
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        public int DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>Total credit hours needed to graduate.</summary>
        public int RequiredCreditHours { get; set; }

        /// <summary>Of the total, how many must come from elective courses in the study plan.</summary>
        public int RequiredElectiveHours { get; set; }

        /// <summary>Minimum cumulative GPA to graduate.</summary>
        public decimal MinimumGraduationGpa { get; set; } = 2.0m;

        /// <summary>
        /// "Math 2": science-track students must pass it before taking level 2 courses (bylaw art. 1). Null for no such rule.
        /// </summary>
        public int? ScienceTrackMathCourseId { get; set; }
        public Course? ScienceTrackMathCourse { get; set; }

        public ICollection<StudyPlanCourse> StudyPlan { get; set; } = new List<StudyPlanCourse>();
        public ICollection<ProgramRequirementGroup> RequirementGroups { get; set; } = new List<ProgramRequirementGroup>();
        public ICollection<Student> Students { get; set; } = new List<Student>();
    }

    public class StudyPlanCourse
    {
        public int ProgramId { get; set; }
        public AcademicProgram? Program { get; set; }

        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public CourseCategory Category { get; set; }

        /// <summary>Suggested study level (1 = first year).</summary>
        public int RecommendedLevel { get; set; } = 1;

        /// <summary>Suggested semester of that level: 1 (Fall) or 2 (Spring); null for electives taken any time.</summary>
        public int? RecommendedSemester { get; set; }

        /// <summary>The part of the program's hours the course counts toward, e.g. "Humanities" (12 hours).</summary>
        public int? RequirementGroupId { get; set; }
        public ProgramRequirementGroup? RequirementGroup { get; set; }
    }

    /// <summary>
    /// A part of a program's hours the student must pass, e.g. the CYS program's 135 hours: humanities 12, math and basic
    /// sciences 21, basic computing 36, applied computing 39, specialization electives 21 and the graduation project 6.
    /// </summary>
    public class ProgramRequirementGroup
    {
        public int Id { get; set; }

        public int ProgramId { get; set; }
        public AcademicProgram? Program { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>Hours of this group the student must pass.</summary>
        public int RequiredHours { get; set; }

        public int SortOrder { get; set; }
    }
}
