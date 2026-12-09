using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.BLL.Programs;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using static CHS.Tests.BylawScenarioScriptTests;

namespace CHS.Tests
{
    /// <summary>
    /// The CYS bylaw's program (part 2) and the rules added with it: requirement groups, course hours (arts. 24/25),
    /// prerequisites (art. 15), the two-part graduation project (art. 22), transfers from the semester system (art. 2,
    /// table 2), levels set once a year (art. 28), honours and failures at the previous college (art. 12), and the
    /// semester calendar (arts. 8, 9, 14). Also builds samples/cys-program.sql (CHS_UPDATE_SAMPLES=1 rewrites it).
    /// </summary>
    public class CysProgramTests
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static async Task<(int ProgramId, Dictionary<string, int> Courses)> CreateCysAsync(TestUniversity u)
        {
            var result = await CysProgram.CreateAsync(u.Service<ICatalogService>(), u.DepartmentId);
            Assert.True(result.Succeeded, result.Message);
            using var db = u.NewContext();
            var codes = CysProgram.Courses.Select(c => c.Code).ToList();
            return (result.Value, await db.Courses.Where(c => codes.Contains(c.Code)).ToDictionaryAsync(c => c.Code, c => c.Id));
        }

        [Fact]
        public async Task CysProgram_MatchesTheBylaw_AndPassesTheCatalogRules()
        {
            using var u = new TestUniversity();
            var (programId, courses) = await CreateCysAsync(u);
            var catalog = u.Service<ICatalogService>();

            // Part 2: 135 hours in six groups; the plan fills every mandatory group exactly.
            var groups = (await catalog.GetRequirementGroupsAsync(programId)).Value!;
            Assert.Equal(new[] { 12, 21, 36, 39, 21, 6 }, groups.Select(g => g.RequiredHours));
            Assert.Equal(135, groups.Sum(g => g.RequiredHours));
            Assert.All(groups.Where(g => g.Name != CysProgram.Electives), g => Assert.Equal(g.RequiredHours, g.PlannedHours));
            Assert.Equal(23 * 3, groups.Single(g => g.Name == CysProgram.Electives).PlannedHours);

            // 114 mandatory hours, and the suggested plan's mandatory hours per semester (the rest are electives).
            var plan = (await catalog.GetStudyPlanAsync(programId)).Value!;
            var mandatory = plan.Where(p => p.Category == CourseCategory.Mandatory && p.CourseCode != "CYS 390").ToList();
            Assert.Equal(114, mandatory.Sum(p => p.CreditHours));
            Assert.Equal(new[] { 16, 16, 17, 17, 15, 15, 9, 9 },
                mandatory.GroupBy(p => (p.RecommendedLevel, p.RecommendedSemester)).OrderBy(g => g.Key).Select(g => g.Sum(p => p.CreditHours)));
            Assert.Equal(23, plan.Count(p => p.Category == CourseCategory.Elective)); // 21 hours = 7 of them

            // Part 2 course tables: every course but the training has 2 lecture hours a week (1 for the project), the
            // content of the bylaw (all but IT 322), and a practical exam exactly when it has lab hours.
            var loaded = (await catalog.GetCoursesAsync(new CourseQuery(), new CHS.BLL.Common.PageRequest { Page = 1, PageSize = 100 })).Items
                .Where(c => courses.ContainsKey(c.Code)).ToDictionary(c => c.Code);
            Assert.Equal(CysProgram.Courses.Count, loaded.Count);
            Assert.All(loaded.Values.Where(c => c.Code != "CYS 390"), c =>
            {
                Assert.Equal(c.Code is "CYS 498" or "CYS 499" ? 1 : 2, c.LectureHours);
                // Art. 24: two hours of exercises or lab count as one credit hour. The bylaw's own table gives three
                // electives lectures only, so they are left as it has them.
                if (c.Code is not ("CS 332" or "CS 340" or "CS 463"))
                    Assert.Equal(c.CreditHours, c.LectureHours + (c.ExerciseHours + c.PracticalHours) / 2);
                Assert.Equal(c.PracticalHours > 0, c.HasPracticalExam);
            });
            Assert.Equal((2, 0, 0), (loaded["H 101"].LectureHours, loaded["H 101"].ExerciseHours, loaded["H 101"].PracticalHours));
            Assert.Equal((2, 2, 0), (loaded["BS 101"].LectureHours, loaded["BS 101"].ExerciseHours, loaded["BS 101"].PracticalHours));
            Assert.Equal((2, 0, 2), (loaded["CYS 312"].LectureHours, loaded["CYS 312"].ExerciseHours, loaded["CYS 312"].PracticalHours));
            Assert.False(loaded["CS 340"].HasPracticalExam);
            Assert.All(loaded.Values.Where(c => c.Code is not ("IT 322" or "CYS 390")), c => Assert.False(string.IsNullOrWhiteSpace(c.Description), c.Code));
            Assert.Null(loaded["IT 322"].Description);
            Assert.StartsWith("This course aims at implementing the system designed in CYS 498", loaded["CYS 499"].Description);

            // Art. 15: a prerequisite of a higher level, or one that isn't mandatory in the program, is refused.
            var higher = await catalog.AddRequisiteAsync(courses["CS 101"], new RequisiteRequest { RequiredCourseId = courses["CYS 312"] });
            Assert.False(higher.Succeeded);
            Assert.Contains("lower code", higher.Message);
            var elective = await catalog.AddRequisiteAsync(courses["CYS 421"], new RequisiteRequest { RequiredCourseId = courses["CS 360"] });
            Assert.False(elective.Succeeded);
            Assert.Contains("mandatory course of CYS", elective.Message);
            var demote = await catalog.SetStudyPlanCourseAsync(programId, new StudyPlanCourseRequest
            {
                CourseId = courses["CS 250"], Category = CourseCategory.Elective, RecommendedLevel = 2
            });
            Assert.False(demote.Succeeded);
            Assert.Contains("must be mandatory", demote.Message);

            // Arts. 24 and 25: 3 hours, 2 for humanities; pass/fail courses (the training) are outside the rule.
            CourseRequest Course(string code, int hours, bool humanities = false, bool passFail = false) => new()
            {
                Code = code, Title = "Test course", CreditHours = hours, DepartmentId = u.DepartmentId, IsHumanities = humanities, IsPassFail = passFail
            };
            Assert.False((await catalog.CreateCourseAsync(Course("CYS 401", 4))).Succeeded);
            Assert.False((await catalog.CreateCourseAsync(Course("H 105", 3, humanities: true))).Succeeded);
            Assert.True((await catalog.CreateCourseAsync(Course("H 106", 2, humanities: true))).Succeeded);
            Assert.True((await catalog.CreateCourseAsync(Course("CYS 391", 4, passFail: true))).Succeeded);

            // Art. 22: Senior Project 1 needs 70% of the hours; Senior Project 2 continues it.
            var project2 = (await catalog.GetCourseAsync(courses["CYS 499"])).Value!;
            Assert.Equal("CYS 498", project2.ContinuesCourseCode);
            Assert.Equal(95, (await catalog.GetCourseAsync(courses["CYS 498"])).Value!.MinimumEarnedHours);
        }

        [Fact]
        public async Task SeniorProject2_IsTakenInTheRegularSemesterRightAfterProject1()
        {
            using var u = new TestUniversity(); // today: 10 Sep 2026, Fall 2026 registration open
            var (programId, courses) = await CreateCysAsync(u);
            var spring2025 = u.AddSemester(Term.Spring, 2025);

            int Student(string number, int project1Semester)
            {
                var id = u.AddStudent(number);
                using (var db = u.NewContext())
                {
                    var s = db.Students.Find(id)!;
                    s.ProgramId = programId;
                    s.EarnedCreditHours = 110;
                    s.Level = 4;
                    db.SaveChanges();
                }
                u.AddCompleted(id, courses["CYS 498"], LetterGrade.B, 3.0m, project1Semester);
                return id;
            }

            var onTime = Student("cys-1", u.SpringId);  // Spring 2026, the regular semester before Fall 2026
            var late = Student("cys-2", spring2025);    // Spring 2025: Fall 2025 and Spring 2026 came between
            var fall = u.AddSection(courses["CYS 499"], u.FallId, hour: 10);
            var summer = u.AddSection(courses["CYS 499"], u.SummerId, hour: 12);
            var registration = u.Service<IRegistrationService>();

            Assert.True((await registration.EnrollAsync(onTime, new EnrollRequest { SectionId = fall })).Succeeded);

            var refused = await registration.EnrollAsync(late, new EnrollRequest { SectionId = fall });
            Assert.False(refused.Succeeded);
            Assert.Contains("right after CYS 498 is passed", refused.Message);

            var available = (await registration.GetAvailableSectionsAsync(late, u.SummerId)).Value!.Single(s => s.Section.Id == summer);
            Assert.False(available.CanEnroll);
            Assert.Contains(available.Reasons, r => r.Contains("isn't taken in a summer semester"));
        }

        [Fact]
        public async Task TransferFromTheSemesterSystem_UsesTable2()
        {
            Assert.Equal(LetterGrade.DPlus, GradingPolicy.TransferLetter(55m, fromSemesterSystem: true));
            Assert.Equal(LetterGrade.D, GradingPolicy.TransferLetter(50m, fromSemesterSystem: true));
            Assert.Equal(LetterGrade.F, GradingPolicy.TransferLetter(49m, fromSemesterSystem: true));
            Assert.Equal(LetterGrade.APlus, GradingPolicy.TransferLetter(95m, fromSemesterSystem: true));
            Assert.Equal(LetterGrade.F, GradingPolicy.TransferLetter(55m, fromSemesterSystem: false));

            using var u = new TestUniversity();
            var student = u.AddStudent("t-1");
            var registrar = u.Service<IRegistrarService>();
            TransferCreditRequest Request(int courseId, bool semesterSystem) => new()
            {
                CourseId = courseId, Institution = "Old institute", OriginalCourse = "Mathematics I", Mark = 55, Reason = "Academic clearing",
                FromSemesterSystem = semesterSystem
            };

            var refused = await registrar.AddTransferCreditAsync(student, Request(u.Math1, false), "registrar");
            Assert.False(refused.Succeeded);
            var added = await registrar.AddTransferCreditAsync(student, Request(u.Math1, true), "registrar");
            Assert.True(added.Succeeded, added.Message);
            Assert.Equal("D+", added.Value!.Letter);
            Assert.True(added.Value.FromSemesterSystem);
        }

        [Fact]
        public void SemesterCalendar_FollowsArticles8_9And14()
        {
            static List<ValidationResult> Check(SemesterRequest r)
            {
                var results = new List<ValidationResult>();
                Validator.TryValidateObject(r, new ValidationContext(r), results, validateAllProperties: true);
                return results;
            }
            var start = new DateOnly(2027, 9, 18);
            SemesterRequest Fall(int addDropDays, int withdrawDays, int weeks) => new()
            {
                Name = "Fall 2027", Term = Term.Fall, Year = 2027, StartDate = start, EndDate = start.AddDays(weeks * 7),
                RegistrationStart = start.AddDays(-14), RegistrationEnd = start.AddDays(7),
                AddDropDeadline = start.AddDays(addDropDays), WithdrawDeadline = start.AddDays(withdrawDays)
            };

            Assert.Empty(Check(Fall(13, 48, 17)));
            Assert.Contains(Check(Fall(14, 48, 17)), r => r.ErrorMessage!.Contains("art. 9"));
            Assert.Contains(Check(Fall(13, 49, 17)), r => r.ErrorMessage!.Contains("art. 14"));
            Assert.Contains(Check(Fall(13, 48, 14)), r => r.ErrorMessage!.Contains("art. 8"));

            // Art. 8: registration opens at least a week before study starts.
            var late = Fall(13, 48, 17);
            late.RegistrationStart = start.AddDays(-6);
            Assert.Contains(Check(late), r => r.ErrorMessage!.Contains("at least a week before"));
            late.RegistrationStart = start.AddDays(-7);
            Assert.Empty(Check(late));

            var summer = new SemesterRequest
            {
                Name = "Summer 2027", Term = Term.Summer, Year = 2027, StartDate = new(2027, 7, 1), EndDate = new(2027, 8, 15),
                RegistrationStart = new(2027, 6, 20), RegistrationEnd = new(2027, 7, 3), AddDropDeadline = new(2027, 7, 5), WithdrawDeadline = new(2027, 7, 30)
            };
            Assert.Contains(Check(summer), r => r.ErrorMessage!.Contains("8 weeks"));
            summer.EndDate = new(2027, 8, 26);
            Assert.Empty(Check(summer));
        }

        #region samples/cys-program.sql
        private const int Fall2025 = 1, Spring2026 = 2, Spring2027 = 4;
        private const int CysDepartment = 3, Karim = 301, Mazen = 302;
        private static readonly TimeSpan Cairo = TimeSpan.FromHours(2);

        [Fact]
        public async Task CysScript_IsCurrent_And_EveryRuleHolds()
        {
            using var world = new World();
            world.Load(File.ReadAllText(SamplePath("sample-data.sql")));
            var (programId, ids) = await BuildAsync(world);
            await world.RecalculateAsync(new[] { Karim, Mazen });
            var script = Render(world, programId, ids);

            // It loads on top of sample-data.sql, with or without bylaw-scenarios.sql, and gives the same rows.
            using (var check = new World())
            {
                check.Load(File.ReadAllText(SamplePath("sample-data.sql")));
                check.Load(File.ReadAllText(SamplePath("bylaw-scenarios.sql")));
                check.Load(script);
                using var a = world.NewContext();
                using var b = check.NewContext();
                Assert.Equal(await a.Courses.CountAsync(c => c.Id > 200), await b.Courses.CountAsync(c => c.Id > 200));
                Assert.Equal(await a.CourseRequisites.CountAsync(r => r.CourseId > 200), await b.CourseRequisites.CountAsync(r => r.CourseId > 200));
                Assert.Equal(
                    await a.Students.Where(s => s.Id > 300).OrderBy(s => s.Id).Select(s => new { s.Id, s.CumulativeGpa, s.EarnedCreditHours, s.Level }).ToListAsync(),
                    await b.Students.Where(s => s.Id > 300).OrderBy(s => s.Id).Select(s => new { s.Id, s.CumulativeGpa, s.EarnedCreditHours, s.Level }).ToListAsync());
            }

            var path = SamplePath("cys-program.sql");
            if (Environment.GetEnvironmentVariable("CHS_UPDATE_SAMPLES") == "1")
                File.WriteAllText(path, script, new UTF8Encoding(false));
            Assert.True(File.Exists(path), "samples/cys-program.sql is missing: run this test with CHS_UPDATE_SAMPLES=1.");
            Assert.True(Normalize(File.ReadAllText(path)) == Normalize(script),
                "samples/cys-program.sql is out of date: run this test with CHS_UPDATE_SAMPLES=1.");

            // Karim: requirement groups, table 2 transfers, his level set once a year, no honours (failed at his old college).
            var records = world.Service<IAcademicRecordService>();
            var karim = (await records.GetDegreeAuditAsync(Karim)).Value!;
            Assert.Equal(6, karim.RequirementGroups!.Count);
            Assert.Equal(new[] { 10, 18, 18, 3, 0, 0 }, karim.RequirementGroups.Select(g => g.EarnedHours));
            Assert.Contains("Humanities and social sciences: 10 of 12 hours.", karim.OutstandingRequirements);
            Assert.Contains(karim.HonoursNotes, n => n.Contains("college they transferred from"));
            var transcript = (await records.GetTranscriptAsync(Karim)).Value!;
            Assert.Equal("D+", transcript.TransferCredits.Single(t => t.CourseCode == "BS 101").Letter);
            Assert.All(transcript.TransferCredits, t => Assert.True(t.FromSemesterSystem));
            using (var db = world.NewContext())
            {
                Assert.Equal(1, db.SemesterRecords.Single(r => r.StudentId == Karim && r.SemesterId == Spring2026).Level); // 32 hours, still level 1
                Assert.Equal(2, db.Students.Find(Karim)!.Level);                                                          // from Fall 2026
            }

            // Mazen passed Senior Project 1 in Spring 2026, so Senior Project 2 in Spring 2027 is refused.
            var mazen = (await world.Service<IRegistrationService>().GetAvailableSectionsAsync(Mazen, Spring2027)).Value!
                .Single(s => s.Section.CourseCode == "CYS 499");
            Assert.False(mazen.CanEnroll);
            Assert.Contains(mazen.Reasons, r => r.Contains("right after CYS 498 is passed"));
            var audit = (await records.GetDegreeAuditAsync(Mazen)).Value!;
            Assert.Contains("Graduation project: 3 of 6 hours.", audit.OutstandingRequirements);
            Assert.Contains(audit.MandatoryCourses, c => c.CourseCode == "CYS 390" && c.Status == "NotTaken");
        }

        private static async Task<(int ProgramId, Dictionary<string, int> Courses)> BuildAsync(World world)
        {
            using (var db = world.NewContext())
            {
                db.Departments.Add(new Department { Id = CysDepartment, Code = "CYS", Name = "Cyber Security", FacultyId = 1 });
                db.SaveChanges();
                // The program's courses get ids from 201, clear of sample-data.sql (1-14) and bylaw-scenarios.sql (101-140).
                db.Database.ExecuteSqlRaw("UPDATE sqlite_sequence SET seq = 200 WHERE name = 'Courses';");
            }
            var created = await CysProgram.CreateAsync(world.Service<ICatalogService>(), CysDepartment);
            Assert.True(created.Succeeded, created.Message);

            using var ctx = world.NewContext();
            var courses = await ctx.Courses.Where(c => c.Id > 200).ToDictionaryAsync(c => c.Code);
            var semesters = await ctx.Semesters.ToDictionaryAsync(s => s.Id);
            int nextSection = 501, nextEnrollment = 5001, nextTransfer = 301; // clear of bylaw-scenarios.sql
            var sections = new Dictionary<(string, int), Section>();

            Section SectionOf(string code, int semesterId)
            {
                if (sections.TryGetValue((code, semesterId), out var existing))
                    return existing;
                var current = semesterId == Spring2027;
                var section = new Section
                {
                    Id = nextSection++, CourseId = courses[code].Id, SemesterId = semesterId, Code = "C1", Capacity = 40,
                    GradeStatus = current ? GradeStatus.NotEntered : GradeStatus.Published
                };
                if (current)
                    section.Meetings.Add(new SectionMeeting
                    {
                        Id = 501, Type = MeetingType.Lecture, Day = DayOfWeek.Thursday, StartTime = new(18, 0), EndTime = new(20, 0), RoomId = 1, InstructorId = 1
                    });
                ctx.Sections.Add(section);
                sections[(code, semesterId)] = section;
                return section;
            }

            void Take(Student student, int semesterId, decimal total, params string[] codes)
            {
                foreach (var code in codes)
                {
                    var course = courses[code];
                    var requested = new DateTimeOffset(semesters[semesterId].RegistrationStart.ToDateTime(new TimeOnly(10, 0)), Cairo).AddMinutes(student.Id - 300);
                    var e = new Enrollment
                    {
                        Id = nextEnrollment++, StudentId = student.Id, SectionId = SectionOf(code, semesterId).Id, Status = EnrollmentStatus.Completed,
                        RequestedAt = requested, DecidedAt = requested.AddDays(1)
                    };
                    e.Midterm = Math.Round(total * 0.2m);
                    if (course.HasPracticalExam)
                    {
                        e.PracticalExam = Math.Round(total * 0.1m);
                        e.Coursework = Math.Round(total * 0.1m);
                    }
                    else
                    {
                        e.Coursework = Math.Round(total * 0.2m);
                    }
                    e.Final = total - e.Midterm - e.Coursework - (e.PracticalExam ?? 0m);
                    GradingService.Calculate(e, course);
                    ctx.Enrollments.Add(e);
                }
            }

            void Transfer(Student student, string code, string institution, string original, decimal mark, bool semesterSystem) =>
                ctx.TransferCredits.Add(new TransferCredit
                {
                    Id = nextTransfer++, StudentId = student.Id, CourseId = courses[code].Id, Institution = institution, OriginalCourse = original,
                    Mark = mark, Letter = GradingPolicy.TransferLetter(mark, semesterSystem), FromSemesterSystem = semesterSystem,
                    Reason = "Academic clearing approved by the board.",
                    ApprovedAt = new DateTimeOffset(student.AdmissionYear, 9, 10, 10, 0, 0, Cairo), ApprovedBy = "registrar"
                });

            Student NewStudent(int id, string number, string name, int admissionYear) => ctx.Students.Add(new Student
            {
                Id = id, StudentNumber = number, FullName = name, Email = name.ToLowerInvariant().Replace(' ', '.') + "@student.example.edu",
                DateOfBirth = new DateOnly(admissionYear - 18, 5, id % 27 + 1), ProgramId = created.Value, AdvisorId = 1, AdmissionYear = admissionYear
            }).Entity;

            // Karim: came from an institute on the semester system (table 2), where he once failed a course.
            var karim = NewStudent(Karim, "20250301", "Karim Fawzy", 2025);
            karim.FailedAtPreviousInstitution = true;
            foreach (var (code, original, mark) in new[]
                     {
                         ("H 101", "English I", 96m), ("H 102", "Communication Skills", 61m), ("BS 101", "Mathematics I", 55m),
                         ("BS 103", "Discrete Structures", 52m), ("BS 131", "Electronics", 70m), ("CS 101", "Computer Basics", 88m)
                     })
                Transfer(karim, code, "Higher Institute of Engineering (semester system)", original, mark, semesterSystem: true);
            Take(karim, Fall2025, 85, "H 103", "H 104", "CS 102", "CS 121", "BS 102", "BS 121");
            Take(karim, Spring2026, 90, "H 201", "CS 203", "CS 211", "CS 220", "IT 230", "BS 210");

            // Mazen: transferred two years from a similar credit-hours college, then passed Senior Project 1 in Spring 2026.
            var mazen = NewStudent(Mazen, "20230302", "Mazen Adly", 2023);
            foreach (var c in CysProgram.Courses.Where(c => !c.Elective && c.Level <= 2 || c.Level == 3 && c.Semester == 1 && !c.Elective)
                         .Select(c => c.Code).Concat(new[] { "CS 360", "CS 340" }))
                Transfer(mazen, c, "Modern Academy for Computer Science", c, 80m, semesterSystem: false);
            Take(mazen, Fall2025, 82, "AI 320", "IT 310", "CYS 321", "CYS 311", "CYS 387", "CYS 425");
            Take(mazen, Spring2026, 84, "CYS 498", "CYS 410", "CYS 411", "CYS 482", "CYS 485");
            SectionOf("CYS 499", Spring2027);

            await ctx.SaveChangesAsync();
            world.UpdateEnrolledCounts();
            return (created.Value, courses.ToDictionary(c => c.Key, c => c.Value.Id));
        }

        private static string Render(World world, int programId, Dictionary<string, int> ids)
        {
            using var db = world.NewContext();
            var sql = new StringBuilder();
            var header = Header.Replace("\r\n", "\n").Replace("{Program}", programId.ToString(Inv));
            foreach (var (code, id) in ids)
                header = header.Replace("{" + code + "}", id.ToString(Inv));
            Assert.DoesNotMatch(@"\{[A-Z]+ [0-9]+\}|\{Program\}", header);
            sql.Append(header);

            Insert(sql, db, "Departments", db.Departments.Where(d => d.Id == CysDepartment).ToList());
            Insert(sql, db, "Programs (135 hours, 21 of them electives)", db.Programs.Where(p => p.Id == programId).ToList());
            Insert(sql, db, "RequirementGroups (bylaw part 2: the parts of the 135 hours)",
                db.RequirementGroups.Where(g => g.ProgramId == programId).OrderBy(g => g.SortOrder).ToList());
            Insert(sql, db, "Courses (3 hours, humanities 2; CYS 390 is the summer training: pass/fail, outside the 135)",
                db.Courses.Where(c => c.Id > 200).OrderBy(c => c.Id).ToList(), c => c.Code);
            Insert(sql, db, "StudyPlanCourses (level and semester of the suggested plan; electives have no semester)",
                db.StudyPlanCourses.Where(p => p.ProgramId == programId).ToList().OrderBy(p => p.CourseId).ToList());
            var codes = db.Courses.Where(c => c.Id > 200).ToDictionary(c => c.Id, c => c.Code);
            Insert(sql, db, "CourseRequisites (art. 15: mandatory courses of the program, not of a higher level)",
                db.CourseRequisites.Where(r => r.CourseId > 200).ToList().OrderBy(r => r.CourseId).ThenBy(r => r.RequiredCourseId).ToList(),
                r => $"{codes[r.CourseId]} needs {codes[r.RequiredCourseId]}");
            Insert(sql, db, "Students (GPA, hours and level as the API calculates them)",
                db.Students.Where(s => s.Id > 300).OrderBy(s => s.Id).ToList(), s => s.Id == Karim
                    ? "art. 12: failed a course at his old institute, so no honours; art. 28: level 2 from Fall 2026"
                    : "art. 22: passed Senior Project 1 in Spring 2026");
            Insert(sql, db, "TransferCredits (Karim: semester system, table 2 of art. 2; Mazen: a credit-hours college)",
                db.TransferCredits.Where(t => t.StudentId > 300).OrderBy(t => t.Id).ToList());
            Insert(sql, db, "Sections", db.Sections.Where(s => s.Id > 500).OrderBy(s => s.Id).ToList(),
                s => codes[s.CourseId] + (s.SemesterId == Spring2027 ? " (Spring 2027)" : ""));
            Insert(sql, db, "SectionMeetings", db.SectionMeetings.Where(m => m.Id > 500).ToList());
            Insert(sql, db, "Enrollments", db.Enrollments.Where(e => e.Id > 5000).OrderBy(e => e.Id).ToList());
            Insert(sql, db, "SemesterRecords (Karim's Spring 2026 is still level 1: levels change at the start of the year)",
                db.SemesterRecords.Where(r => r.StudentId > 300).ToList().OrderBy(r => r.StudentId).ThenBy(r => r.SemesterId).ToList());

            sql.Append($"""

                {UsersMarker} (password for both: Test@12345) */
                DECLARE @hash nvarchar(max) = N'AQAAAAIAAYagAAAAEHoc2A/D4bxRLLmcEGof0VQWTnOBUHMcWhReqmZe78X+fMdJiyOrFYKj2w4oz567Tg==';

                INSERT dbo.AspNetUsers (Id, DisplayName, StudentId, InstructorId, ExternalSubject, UserName, NormalizedUserName, Email, NormalizedEmail,
                                        EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled,
                                        LockoutEnd, LockoutEnabled, AccessFailedCount)
                SELECT v.Id, v.DisplayName, v.StudentId, NULL, NULL, v.UserName, UPPER(v.UserName), v.Email, UPPER(v.Email),
                       1, @hash, REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N''), CONVERT(nvarchar(36), NEWID()), NULL, 0, 0,
                       NULL, 1, 0
                FROM (VALUES

                """.Replace("\r\n", "\n"));
            sql.Append(string.Join(",\n", db.Students.Where(s => s.Id > 300).OrderBy(s => s.Id).ToList()
                .Select(s => $" ({Lit("user-s" + s.Id)}, {Lit(s.FullName)}, {Lit(s.Id)}, {Lit(s.StudentNumber)}, {Lit(s.Email)})")));
            sql.Append("""

                ) v(Id, DisplayName, StudentId, UserName, Email)
                WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers u WHERE u.NormalizedUserName = UPPER(v.UserName) OR u.NormalizedEmail = UPPER(v.Email));

                INSERT dbo.AspNetUserRoles (UserId, RoleId)
                SELECT u.Id, r.Id
                FROM dbo.AspNetUsers u
                JOIN dbo.AspNetRoles r ON r.NormalizedName = N'STUDENT'
                WHERE u.StudentId > 300
                  AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles x WHERE x.UserId = u.Id AND x.RoleId = r.Id);

                COMMIT TRANSACTION;

                PRINT 'CYS program loaded. Sign in as 20250301 (Karim) or 20230302 (Mazen) with the password Test@12345.';

                """.Replace("\r\n", "\n"));
            return sql.ToString();
        }

        private const string Header = """
            /* =====================================================================================
               Credit Hours System - the CYS bylaw's program (SQL Server)
               -------------------------------------------------------------------------------------
               GENERATED by CHS.Tests/CysProgramTests.cs from CHS.BLL/Programs/CysProgram.cs (the same definition the
               API's demo data uses). Run that test with CHS_UPDATE_SAMPLES=1 to rewrite this file. The program was built
               through the catalog service, so the bylaw's course-hour and prerequisite rules accepted every row.

               Use only on a development or test database, never in production.

               How to load it:
                 1. Load samples/sample-data.sql first (bylaw-scenarios.sql is optional, before or after this script).
                 2. Run this script against the same database, then start the API.

               What it adds: department 3 (Cyber Security), program {Program} (CYS, 135 hours) in six requirement groups
               (humanities 12, math and basic sciences 21, basic computing 36, applied computing 39, electives 21,
               graduation project 6), 62 courses with their prerequisites and the suggested study plan, the summer
               training (CYS 390, pass/fail, 4 hours outside the 135), and two students (password Test@12345):
                 Karim Fawzy (301, 20250301)  and  Mazen Adly (302, 20230302)

               WHAT TO TRY (paths are under /api/v1)
               Part 2      GET  programs/{Program}/requirement-groups        -> the six groups; PlannedHours equals RequiredHours
                           GET  programs/{Program}/study-plan                -> level and semester of every course (the suggested plan)
                           GET  students/301/degree-audit             -> Karim: hours passed in each group, e.g. humanities 10 of 12
               Art. 2      GET  students/301/transcript               -> Karim's semester-system transfers: BS 101 55% = D+, BS 103 52% = D
                           POST students/301/transfer-credits {"courseId": {CS 102}, "mark": 55, "fromSemesterSystem": false, ...}
                                -> refused: 55% is not a pass on the credit-hours scale (with true it is D+)
               Art. 12     Karim's degree audit: no honours, he failed a course at his old institute (PUT students/301,
                           failedAtPreviousInstitution)
               Art. 28     Karim passed 32 hours after Fall 2025 but stayed level 1 in Spring 2026; level 2 from Fall 2026
               Art. 22     GET  students/302/available-sections/4     -> Mazen: CYS 499 (Senior Project 2) refused, he passed
                           CYS 498 in Spring 2026 and it must follow in the next regular semester (Fall 2026)
               Art. 15     POST courses/{CS 101}/requisites {"requiredCourseId": {CYS 312}}  -> refused: higher level
                           POST courses/{CYS 421}/requisites {"requiredCourseId": {CS 360}}  -> refused: CS 360 is an elective
                           PUT  programs/{Program}/study-plan {"courseId": {CS 250}, "category": "Elective", "recommendedLevel": 2}
                                -> refused: CS 250 is a prerequisite of other courses
               Arts. 24/25 POST courses {"code": "CYS 401", "creditHours": 4, ...}  -> refused: 3 hours (2 for humanities)
               Arts. 8/9/14 POST semesters with the withdrawal deadline after week 7 (or add/drop after week 2, or fewer
                           than 15 weeks) -> refused
               ===================================================================================== */

            SET XACT_ABORT ON;
            SET NOCOUNT ON;

            IF EXISTS (SELECT 1 FROM dbo.Programs WHERE Code = N'CYS')
                THROW 50000, 'The CYS program is already in the database (the API''s demo data creates it too).', 1;

            BEGIN TRANSACTION;

            """;
        #endregion
    }
}
