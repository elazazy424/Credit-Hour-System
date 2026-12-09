using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL.Entities;

namespace CHS.BLL.Programs
{
    /// <summary>
    /// The Bachelor of Computers and Information Technology, Cyber Security program, as the CYS bylaw (part 2) defines it:
    /// 135 credit hours in six requirement groups, the courses with their prerequisites, and the suggested study plan
    /// (a guide, not binding on the student). The summer training (4 hours, pass/fail) is required on top of the 135.
    /// </summary>
    public static class CysProgram
    {
        public const string Code = "CYS";
        public const string Name = "Bachelor of Computers and IT - Cyber Security";
        public const int RequiredHours = 135;
        public const int ElectiveHours = 21;

        public const string Humanities = "Humanities and social sciences";
        public const string BasicSciences = "Mathematics and basic sciences";
        public const string BasicComputing = "Basic computing sciences";
        public const string AppliedComputing = "Applied computing sciences";
        public const string Electives = "Specialization electives";
        public const string Project = "Graduation project";

        /// <summary>The requirement groups and the hours each needs (they add up to 135).</summary>
        public static readonly IReadOnlyList<(string Name, int Hours)> Groups = new[]
        {
            (Humanities, 12), (BasicSciences, 21), (BasicComputing, 36), (AppliedComputing, 39), (Electives, 21), (Project, 6)
        };

        /// <summary>
        /// One course. Level and Semester place it in the suggested plan (Semester null: an elective, or the summer
        /// training, taken any time). Group null: outside the 135 hours (the summer training).
        /// </summary>
        public sealed record CourseDefinition(string Code, string Title, int Hours, string? Group, bool Elective, int Level, int? Semester,
            string[] Prerequisites, bool PassFail = false, int? MinimumEarnedHours = null, string? Continues = null)
        {
            public bool IsHumanities => Group == Humanities;

            /// <summary>Weekly lecture, exercise and practical hours, from the course tables of the bylaw (part 2).</summary>
            public (int Lecture, int Exercise, int Practical) Weekly => WeeklyHours(Code);

            /// <summary>A course with lab hours has a practical exam (10 of the 40 coursework marks, art. 27).</summary>
            public bool Practical => Weekly.Practical > 0;

            /// <summary>The course content from the bylaw (part 2); null where the bylaw has none.</summary>
            public string? Description => Descriptions.Value.GetValueOrDefault(Code);
        }

        /// <summary>
        /// The weekly teaching hours in the bylaw's course tables. Humanities: 2 lecture hours (art. 25). Basic sciences:
        /// 2 lecture + 2 exercise, except Statistics and Probabilities (1) with 2 lab hours. Computing courses: 2 lecture +
        /// 2 lab, except three electives the table gives lectures only (CS 332, CS 340, CS 463: fewer than art. 24's
        /// 2 + 2, kept as the table has them). The project: 1 lecture + 2 exercise + 2 lab. The tables leave
        /// IT 230, CYS 411 and CYS 421 blank; they get the 2 + 2 lab of the other applied courses (art. 24).
        /// </summary>
        public static (int Lecture, int Exercise, int Practical) WeeklyHours(string code) => code switch
        {
            _ when code.StartsWith("H ") => (2, 0, 0),
            "BS 121" => (2, 0, 2),
            _ when code.StartsWith("BS ") => (2, 2, 0),
            "CS 332" or "CS 340" or "CS 463" => (2, 0, 0),
            "CYS 498" or "CYS 499" => (1, 2, 2),
            "CYS 390" => (0, 0, 0),   // summer training: 30 hours a week for 6 weeks (art. 21), not a weekly timetable
            _ => (2, 0, 2),
        };

        /// <summary>
        /// The course content of part 2 of the bylaw, by course code. IT 322 has none: the bylaw repeats the Digital
        /// Image Processing (CS 443) text under it.
        /// </summary>
        private static readonly Lazy<Dictionary<string, string>> Descriptions = new(() =>
        {
            using var stream = typeof(CysProgram).Assembly.GetManifestResourceStream("CysCourseDescriptions.json")
                ?? throw new InvalidOperationException("The CYS course descriptions resource is missing.");
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        });

        private static CourseDefinition H(string code, string title, int level, int semester) =>
            new(code, title, 2, Humanities, false, level, semester, Array.Empty<string>());

        private static CourseDefinition Bs(string code, string title, int level, int semester, params string[] pre) =>
            new(code, title, 3, BasicSciences, false, level, semester, pre);

        private static CourseDefinition Core(string code, string title, int level, int semester, params string[] pre) =>
            new(code, title, 3, BasicComputing, false, level, semester, pre);

        private static CourseDefinition Applied(string code, string title, int level, int semester, params string[] pre) =>
            new(code, title, 3, AppliedComputing, false, level, semester, pre);

        private static CourseDefinition Elective(string code, string title, params string[] pre) =>
            new(code, title, 3, Electives, true, code.First(char.IsDigit) - '0', null, pre);

        /// <summary>Hours a student must have passed before Senior Project 1: 70% of the 135 (art. 22).</summary>
        public static int ProjectMinimumHours => (int)Math.Ceiling(RequiredHours * 0.7m);

        public static readonly IReadOnlyList<CourseDefinition> Courses = new[]
        {
            // Humanities and social sciences (12 hours, all mandatory, 2 hours each).
            H("H 101", "English Language", 1, 1),
            H("H 102", "Creative Thinking and Communication Skills", 1, 1),
            H("H 103", "Technical Report Writing", 1, 2),
            H("H 104", "Business Administration", 1, 2),
            H("H 201", "Work Ethics", 2, 1),
            H("H 203", "Societal Issues", 2, 2),

            // Mathematics and basic sciences (21 hours).
            Bs("BS 101", "Calculus", 1, 1),
            Bs("BS 103", "Discrete Mathematics", 1, 1),
            Bs("BS 131", "Electronics", 1, 1),
            Bs("BS 102", "Linear Algebra", 1, 2),
            Bs("BS 121", "Statistics and Probabilities (1)", 1, 2),
            Bs("BS 210", "Statistics and Probabilities (2)", 2, 1, "BS 121"),
            Bs("BS 201", "Number Theory", 2, 2, "BS 101"),

            // Basic computing sciences (36 hours).
            Core("CS 101", "Introduction to Computer Science", 1, 1),
            Core("CS 102", "Computer Programming", 1, 2),
            Core("CS 121", "Logic Design", 1, 2, "BS 131"),
            Core("CS 203", "Object-Oriented Programming", 2, 1, "CS 102"),
            Core("CS 211", "Introduction to Databases", 2, 1),
            Core("CS 220", "Computer Organization and Assembly Language", 2, 1, "CS 121"),
            Core("CS 201", "Data Structures", 2, 2, "CS 102"),
            Core("CS 206", "Web Programming", 2, 2, "CS 102"),
            Core("CS 250", "Computer Networks", 2, 2, "IT 230"),
            Core("CS 260", "Software Engineering", 2, 2, "CS 203"),
            Core("CS 312", "Algorithms Analysis and Design", 3, 1, "CS 201"),
            Core("CS 331", "Theory of Operating Systems", 3, 1, "CS 220"),

            // Applied computing sciences (39 hours).
            Applied("IT 230", "Data Communication", 2, 1, "BS 131"),
            Applied("CS 313", "Network and Web Programming", 3, 1, "CS 250", "CS 203"),
            Applied("CYS 312", "Fundamentals of Cyber Security", 3, 1),
            Applied("IT 322", "Digital Signal Processing", 3, 1, "BS 102"),
            Applied("AI 320", "Artificial Intelligence for Cyber Security", 3, 2),
            Applied("IT 310", "Cryptography", 3, 2, "CYS 312"),
            Applied("CYS 321", "Computer Security and Privacy", 3, 2, "CYS 312"),
            Applied("CYS 311", "Wireless and Mobile Networks", 3, 2, "CS 250"),
            Applied("CYS 387", "Cyber Security for the Internet of Things", 3, 2, "CYS 312"),
            Applied("CYS 410", "Cloud Computing and Network Virtualization", 4, 1, "CS 250"),
            Applied("CYS 411", "Ethical Hacking", 4, 1, "CYS 312"),
            Applied("CYS 420", "Digital Forensics", 4, 2, "CYS 312"),
            Applied("CYS 421", "Computer Network Defense", 4, 2),

            // Specialization electives (21 hours chosen from these).
            Elective("CS 332", "Real-Time Systems", "CS 331"),
            Elective("CS 340", "Computer Graphics", "CS 203"),
            Elective("CS 360", "Artificial Intelligence"),
            Elective("CS 432", "Distributed Systems", "CS 331"),
            Elective("CS 443", "Digital Image Processing", "IT 322"),
            Elective("CS 462", "Machine Learning", "BS 121", "BS 210"),
            Elective("CS 463", "Embedded Systems", "CS 331"),
            Elective("CYS 300", "Selected Topics - Level 3"),
            Elective("CYS 324", "Computer Networks 2", "CS 250"),
            Elective("CYS 327", "Network Performance and Evaluation", "CS 250", "CS 203"),
            Elective("CYS 329", "Communication Technology", "CS 250"),
            Elective("CYS 353", "Mobile Computing", "CS 250"),
            Elective("CYS 354", "Grid Computing", "CS 250"),
            Elective("CYS 400", "Selected Topics - Level 4"),
            Elective("CYS 425", "Secure Programming", "CYS 321"),
            Elective("CYS 428", "Wireless Sensor Networks", "CYS 311"),
            Elective("CYS 466", "Semantic Web", "CS 313"),
            Elective("CYS 473", "Advanced Cryptography and Cryptanalysis", "IT 310"),
            Elective("CYS 482", "Pattern Recognition for Cyber Security", "CYS 312"),
            Elective("CYS 484", "Enterprise Server Management and Security", "CYS 321"),
            Elective("CYS 485", "Malware Analysis and Reverse Engineering", "CYS 321"),
            Elective("CYS 486", "Advanced Topics in Cyber Security", "CYS 312"),
            Elective("CYS 488", "Cloud Computing Security"),

            // Graduation project (6 hours): two parts over two consecutive regular semesters, after 70% of the hours (art. 22).
            new("CYS 498", "Senior Project 1", 3, Project, false, 4, 1, Array.Empty<string>(), MinimumEarnedHours: ProjectMinimumHours),
            new("CYS 499", "Senior Project 2", 3, Project, false, 4, 2, new[] { "CYS 498" }, Continues: "CYS 498"),

            // Summer training (art. 21): 4 hours, pass/fail, after 66 hours; required but outside the 135 hours and the GPA.
            // The bylaw gives it no code; CYS 390 is this system's choice.
            new("CYS 390", "Summer Training", 4, null, false, 3, null, Array.Empty<string>(), PassFail: true, MinimumEarnedHours: 66),
        };

        /// <summary>
        /// Creates the program through the catalog service, so every catalog rule (course hours, prerequisites) checks the
        /// bylaw's own data. Returns the program id.
        /// </summary>
        public static async Task<Result<int>> CreateAsync(ICatalogService catalog, int departmentId, CancellationToken ct = default)
        {
            var program = await catalog.CreateProgramAsync(new ProgramRequest
            {
                Code = Code, Name = Name, DepartmentId = departmentId,
                RequiredCreditHours = RequiredHours, RequiredElectiveHours = ElectiveHours, MinimumGraduationGpa = 2.0m
            }, ct);
            if (!program.Succeeded)
                return Fail(program.Message);
            var programId = program.Value!.Id;

            var groupIds = new Dictionary<string, int>();
            var order = 1;
            foreach (var (name, hours) in Groups)
            {
                var group = await catalog.CreateRequirementGroupAsync(programId,
                    new RequirementGroupRequest { Name = name, RequiredHours = hours, SortOrder = order++ }, ct);
                if (!group.Succeeded)
                    return Fail(group.Message, name);
                groupIds[name] = group.Value!.Id;
            }

            var courseIds = new Dictionary<string, int>();
            foreach (var c in Courses)
            {
                var course = await catalog.CreateCourseAsync(new CourseRequest
                {
                    Code = c.Code, Title = c.Title, Description = c.Description, CreditHours = c.Hours, DepartmentId = departmentId,
                    LectureHours = c.Weekly.Lecture, ExerciseHours = c.Weekly.Exercise, PracticalHours = c.Weekly.Practical,
                    HasPracticalExam = c.Practical, IsPassFail = c.PassFail, IsHumanities = c.IsHumanities,
                    MinimumEarnedHours = c.MinimumEarnedHours,
                    ContinuesCourseId = c.Continues == null ? null : courseIds[c.Continues]
                }, ct);
                if (!course.Succeeded)
                    return Fail(course.Message, c.Code);
                courseIds[c.Code] = course.Value!.Id;

                var plan = await catalog.SetStudyPlanCourseAsync(programId, new StudyPlanCourseRequest
                {
                    CourseId = courseIds[c.Code],
                    Category = c.Elective ? CourseCategory.Elective : CourseCategory.Mandatory,
                    RecommendedLevel = c.Level,
                    RecommendedSemester = c.Semester,
                    RequirementGroupId = c.Group == null ? null : groupIds[c.Group]
                }, ct);
                if (!plan.Succeeded)
                    return Fail(plan.Message, c.Code);
            }

            // Prerequisites last: art. 15 needs each prerequisite to be a mandatory course of the plan already.
            foreach (var c in Courses)
                foreach (var required in c.Prerequisites)
                {
                    var added = await catalog.AddRequisiteAsync(courseIds[c.Code], new RequisiteRequest { RequiredCourseId = courseIds[required] }, ct);
                    if (!added.Succeeded)
                        return Fail(added.Message, $"{c.Code} needs {required}");
                }

            return Result<int>.Ok(programId);
        }

        private static Result<int> Fail(string? message, string? what = null) =>
            Result<int>.Invalid(what == null ? message ?? "Failed." : $"{what}: {message}");
    }
}
