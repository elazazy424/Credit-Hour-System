using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using CHS.BLL;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CHS.Tests
{
    /// <summary>
    /// Builds samples/bylaw-scenarios.sql: one student (or section) for each bylaw rule, on top of samples/sample-data.sql.
    /// The scenarios are written here with the real model; GPAs, hours, warnings and standings come from the real
    /// AcademicRecordService, so the script holds the same values the API would calculate. The test then checks every
    /// scenario through the services and that the committed script matches what this code generates.
    /// To rewrite the script after changing a scenario: set CHS_UPDATE_SAMPLES=1 and run this test.
    /// </summary>
    public class BylawScenarioScriptTests
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly TimeSpan Cairo = TimeSpan.FromHours(2);

        /// <summary>The day the scenarios are written for: registration for Spring 2027 is open, Fall 2026 withdrawals closed on 6 Nov.</summary>
        private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

        /// <summary>A day in week 7 of Fall 2026 (study started 19 Sep), when withdrawals are still open.</summary>
        private static readonly DateTimeOffset WeekSeven = new(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);

        // Courses of sample-data.sql.
        private const int MTH101 = 1, MTH102 = 2, CSE101 = 3, CSE102 = 4, CSE102L = 5, CSE201 = 6, CSE221 = 7, CSE351 = 8,
            MTH201 = 9, CSE361 = 10, HUM101 = 11, CSE399 = 13, CSE499 = 14;

        // Semesters of sample-data.sql, then the ones added here.
        private const int Fall2025 = 1, Spring2026 = 2, Fall2026 = 3, Spring2027 = 4, Summer2026 = 119;
        private static int Fall(int year) => 101 + (year - 2016) * 2;     // Fall 2016 = 101 ... Fall 2024 = 117
        private static int Spring(int year) => 102 + (year - 2017) * 2;   // Spring 2017 = 102 ... Spring 2025 = 118

        /// <summary>GEN201 ... GEN240, general electives added here (ids 101 ... 140).</summary>
        private static int Gen(int number) => 100 + (number - 200);
        private static int[] Gens(int from, int to) => Enumerable.Range(from, to - from + 1).Select(Gen).ToArray();

        private const int DrMona = 2, EngOmar = 3, TaSara = 6;

        private static string Root
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "samples")))
                    dir = dir.Parent;
                return dir?.FullName ?? throw new DirectoryNotFoundException("samples folder not found");
            }
        }

        internal static string SamplePath(string name) => Path.Combine(Root, "samples", name);

        [Fact]
        public async Task BylawScenarios_ScriptIsCurrent_And_EveryRuleHolds()
        {
            using var world = new World();
            world.Load(File.ReadAllText(SamplePath("sample-data.sql")));

            var built = Build(world);
            await world.RecalculateAsync(built.StudentIds);
            var script = Render(world, built);

            // The script loads on top of sample-data.sql (checked here on SQLite) and gives the same rows.
            using (var check = new World())
            {
                check.Load(File.ReadAllText(SamplePath("sample-data.sql")));
                check.Load(script);
                using var a = world.NewContext();
                using var b = check.NewContext();
                Assert.Equal(await a.Enrollments.CountAsync(), await b.Enrollments.CountAsync());
                Assert.Equal(await a.SemesterRecords.CountAsync(), await b.SemesterRecords.CountAsync());
                Assert.Equal(
                    await a.Students.OrderBy(s => s.Id).Select(s => new { s.Id, s.CumulativeGpa, s.EarnedCreditHours, s.Standing, s.Status, s.WarningCount }).ToListAsync(),
                    await b.Students.OrderBy(s => s.Id).Select(s => new { s.Id, s.CumulativeGpa, s.EarnedCreditHours, s.Standing, s.Status, s.WarningCount }).ToListAsync());
            }

            var path = SamplePath("bylaw-scenarios.sql");
            if (Environment.GetEnvironmentVariable("CHS_UPDATE_SAMPLES") == "1")
                File.WriteAllText(path, script, new UTF8Encoding(false));
            Assert.True(File.Exists(path), "samples/bylaw-scenarios.sql is missing: run this test with CHS_UPDATE_SAMPLES=1.");
            Assert.True(Normalize(File.ReadAllText(path)) == Normalize(script),
                "samples/bylaw-scenarios.sql is out of date: run this test with CHS_UPDATE_SAMPLES=1.");

            Assert.Empty(world.CalendarProblems());
            await CheckScenariosAsync(world, built);
        }

        internal static string Normalize(string s) => s.Replace("\r\n", "\n").TrimEnd();

        #region The scenarios
        private sealed record Built(IReadOnlyList<int> StudentIds, Dictionary<string, int> Students, Dictionary<string, int> Sections,
            Dictionary<string, int> Enrollments);

        private static Built Build(World world)
        {
            using var db = world.NewContext();
            var b = new Builder(db);

            // ---------------------------------------------------------------- Semesters before Fall 2025, and Summer 2026
            for (var year = 2016; year <= 2024; year++)
                b.AddSemester(Fall(year), Term.Fall, year);
            for (var year = 2017; year <= 2025; year++)
                b.AddSemester(Spring(year), Term.Spring, year);
            db.Semesters.Add(new Semester
            {
                Id = Summer2026, Name = "Summer 2026", Term = Term.Summer, Year = 2026,
                StartDate = new(2026, 6, 20), EndDate = new(2026, 8, 20), RegistrationStart = new(2026, 6, 10), RegistrationEnd = new(2026, 6, 22),
                AddDropDeadline = new(2026, 6, 25), WithdrawDeadline = new(2026, 7, 25)
            });

            // ---------------------------------------------------------------- A teaching assistant (can enter grades, can't submit them)
            db.Instructors.Add(new Instructor { Id = TaSara, FullName = "Eng. Sara Hamdy", Email = "sara.hamdy@uni.example.edu", Rank = InstructorRank.TeachingAssistant, DepartmentId = 1 });

            // ---------------------------------------------------------------- General electives GEN201 ... GEN240 (GEN201 and GEN202 are CS electives)
            for (var n = 201; n <= 240; n++)
                db.Courses.Add(new Course
                {
                    Id = Gen(n), Code = $"GEN{n}", Title = $"General Elective {n - 200:00}", Description = "General studies elective.",
                    CreditHours = 3, IsActive = true, DepartmentId = 1
                });
            db.StudyPlanCourses.AddRange(
                new StudyPlanCourse { ProgramId = 1, CourseId = Gen(201), Category = CourseCategory.Elective, RecommendedLevel = 3 },
                new StudyPlanCourse { ProgramId = 1, CourseId = Gen(202), Category = CourseCategory.Elective, RecommendedLevel = 3 });
            db.SaveChanges();
            b.LoadCatalog();

            // ---------------------------------------------------------------- Sections used by the scenarios (Fall 2026 and Spring 2027)
            var cse221b = b.Section(CSE221, Fall2026, "02", note: "minimum load (Omar, Laila), attendance bar (Khaled)");
            var mth201b = b.Section(MTH201, Fall2026, "02");
            var gen201 = b.Section(Gen(201), Fall2026);
            var draft1 = b.Section(Gen(202), Fall2026, status: GradeStatus.Draft, note: "incompletes: Rana (I), Tamer (missed final, coursework under 60%)");
            var draft2 = b.Section(Gen(203), Fall2026, status: GradeStatus.Draft, note: "incompletes: Rana (I)");
            var draft3 = b.Section(Gen(204), Fall2026, status: GradeStatus.Draft, note: "incompletes: Rana (a third one is refused)");
            var taSection = b.Section(Gen(209), Fall2026, status: GradeStatus.Draft, instructorId: TaSara, note: "taught by a teaching assistant: marks complete, ta.sara can't submit");
            var training = b.Section(CSE399, Spring2027, minimum: 10, note: "pass/fail, needs 66 hours passed");
            var project = b.Section(CSE499, Spring2027, minimum: 10, note: "graduation project, needs 96 hours passed");
            var small = b.Section(Gen(206), Spring2027, minimum: 10, note: "2 of at least 10 students: the registrar can cancel it");
            var hybrid = b.Section(Gen(207), Spring2027, minimum: 10, note: "hybrid 70% face to face; final clashes with CSE351 (section 12)", setup: s =>
            {
                s.DeliveryMode = DeliveryMode.Hybrid;
                s.FaceToFacePercent = 70;
                s.FinalExamAt = new DateTimeOffset(2027, 6, 1, 10, 0, 0, Cairo);
            });
            var noClash = b.Section(Gen(208), Spring2027, minimum: 10, note: "final 2 hours after CSE351's: no clash", setup: s =>
                s.FinalExamAt = new DateTimeOffset(2027, 6, 1, 11, 0, 0, Cairo));

            var students = new Dictionary<string, int>();
            var enrollments = new Dictionary<string, int>();
            Student S(int id, string number, string name, int admissionYear, int advisor, string note, Action<Student>? setup = null)
            {
                var s = b.Student(id, number, name, admissionYear, advisor, note);
                setup?.Invoke(s);
                students[name.Split(' ')[0]] = id;
                return s;
            }

            // ---------------------------------------------------------------- Art. 13 and 14: minimum load
            var omar = S(101, "20250101", "Omar Khaled", 2025, DrMona,
                "art. 13/14 minimum load: 9 hours in Fall 2026 (a withdrawal is refused), only 3 in Spring 2027 (on the under-minimum list)");
            b.Take(omar, Fall2025, 88, MTH101, CSE101, HUM101);
            b.Take(omar, Spring2026, 87, MTH102, CSE102, CSE102L);
            enrollments["OmarWithdraw"] = b.Register(omar, cse221b).Id;
            b.Register(omar, mth201b);
            b.Register(omar, gen201);
            b.Register(omar, b.Section(CSE201, Spring2027));

            var laila = S(102, "20250102", "Laila Fouad", 2025, DrMona,
                "art. 13 minimum load exceptions for Fall 2026 and Spring 2027: may withdraw below 9 hours, not on the under-minimum list");
            b.Take(laila, Fall2025, 78, MTH101, CSE101, HUM101);
            b.Take(laila, Spring2026, 79, MTH102, CSE102, CSE102L);
            enrollments["LailaWithdraw"] = b.Register(laila, cse221b).Id;
            b.Register(laila, mth201b);
            b.Register(laila, gen201);
            b.Register(laila, b.Section(CSE201, Spring2027));
            db.MinimumLoadExceptions.AddRange(
                new MinimumLoadException { StudentId = laila.Id, SemesterId = Fall2026, Reason = "Medical report: reduced load approved by the board.", ApprovedAt = At(2026, 11, 20), ApprovedBy = "registrar" },
                new MinimumLoadException { StudentId = laila.Id, SemesterId = Spring2027, Reason = "Medical report: reduced load approved by the board.", ApprovedAt = At(2026, 11, 26), ApprovedBy = "registrar" });

            // ---------------------------------------------------------------- Art. 17: incompletes
            var rana = S(103, "20250103", "Rana Hesham", 2025, DrMona,
                "art. 17 incompletes: CSE102 is I from Spring 2026 (make-up final until 2027-07-31); two I's in Fall 2026, a third is refused");
            b.Take(rana, Fall2025, 90, MTH101, CSE101, HUM101);
            b.Take(rana, Spring2026, 85, MTH102);
            enrollments["RanaMakeup"] = b.Incomplete(rana, b.Section(CSE102, Spring2026), 16, 15).Id;
            b.Incomplete(rana, draft1, 17, 16);
            b.Incomplete(rana, draft2, 16, 18);
            enrollments["RanaThird"] = b.Register(rana, draft3, midterm: 18, coursework: 17).Id;

            var tamer = S(104, "20230104", "Tamer Said", 2023, EngOmar,
                "art. 17: GEN205 is I from Spring 2024, past its deadline (2025-07-31): expiring makes it W; Fall 2026 GEN202 coursework 14/40, a missed final gives W");
            b.Take(tamer, Fall(2023), 77, MTH101, CSE101, HUM101);
            enrollments["TamerExpired"] = b.Incomplete(tamer, b.Section(Gen(205), Spring(2024)), 15, 14).Id;
            b.Take(tamer, Spring(2024), 78, MTH102, CSE102);
            b.Take(tamer, Fall(2024), 76, CSE201, CSE102L, Gen(218));
            b.Take(tamer, Spring(2025), 74, CSE221, MTH201);
            b.Take(tamer, Fall2025, 79, Gen(219), Gen(220));
            b.Take(tamer, Spring2026, 78, Gen(221), Gen(222));
            enrollments["TamerMissedFinal"] = b.Register(tamer, draft1, midterm: 8, coursework: 6).Id;
            b.Register(tamer, taSection, midterm: 17, coursework: 16, final: 50);

            // ---------------------------------------------------------------- Arts. 21 and 22: pass/fail and hours passed before a course
            var mostafa = S(105, "20220105", "Mostafa Gamal", 2022, EngOmar,
                "arts. 21/22: 72 hours passed - may register CSE399 (needs 66) but not CSE499 (needs 96)");
            b.Take(mostafa, Fall(2022), 86, MTH101, CSE101, Gen(203));
            b.Take(mostafa, Spring(2023), 85, MTH102, CSE102, HUM101, CSE102L);
            b.Take(mostafa, Fall(2023), 82, CSE201, CSE221, MTH201);
            b.Take(mostafa, Spring(2024), 84, Gens(204, 206));
            b.Take(mostafa, Fall(2024), 83, Gen(207), Gen(208), Gen(210));
            b.Take(mostafa, Spring(2025), 84, Gens(211, 213));
            b.Take(mostafa, Fall2025, 82, Gens(214, 216));
            b.Take(mostafa, Spring2026, 83, Gens(217, 219));
            b.Register(mostafa, taSection, midterm: 18, coursework: 17, final: 52);
            b.Register(mostafa, gen201);

            var yara = S(106, "20210106", "Yara Nabil", 2021, DrMona,
                "art. 13: 117 of 136 hours, can graduate this year, so 21 hours (GPA alone allows 18); art. 3: no more transfers (over 75%); " +
                "art. 21: NP in CSE399 (Summer 2026); art. 26: GEN207's final clashes with her CSE351");
            b.Take(yara, Fall(2021), 76, MTH101, CSE101, HUM101, Gen(203), Gen(204));
            b.Take(yara, Spring(2022), 77, MTH102, CSE102, CSE102L, Gen(205), Gen(206));
            b.Take(yara, Fall(2022), 76, CSE201, CSE221, MTH201, Gen(207));
            b.Take(yara, Spring(2023), 78, Gens(208, 211));
            b.Take(yara, Fall(2023), 76, Gens(212, 215));
            b.Take(yara, Spring(2024), 77, Gens(216, 219));
            b.Take(yara, Fall(2024), 78, CSE361, Gen(220), Gen(221), Gen(222));
            b.Take(yara, Spring(2025), 76, Gens(223, 226));
            b.Take(yara, Fall2025, 77, Gen(201), Gen(227), Gen(228));
            b.Take(yara, Spring2026, 78, Gen(202), Gen(229), Gen(230));
            b.Take(yara, Summer2026, 50, CSE399);
            b.Register(yara, b.Section(Gen(231), Fall2026));
            b.Register(yara, b.Section(CSE351, Spring2027));

            // ---------------------------------------------------------------- Arts. 1-3: transfers, program changes, science track, auditors
            var hossam = S(107, "20240107", "Hossam Fathy", 2024, EngOmar,
                "art. 3: MTH101 and CSE101 transferred from another university; changed program once (one change left)", s => s.ProgramChanges = 1);
            db.TransferCredits.AddRange(
                b.Transfer(hossam, MTH101, "Ain Shams University", "MATH 101 Calculus 1", 78),
                b.Transfer(hossam, CSE101, "Ain Shams University", "CS 110 Programming 1", 88));
            b.Take(hossam, Fall(2024), 82, MTH102, CSE102, CSE102L, HUM101);
            b.Take(hossam, Spring(2025), 83, CSE201, CSE221, MTH201);
            b.Take(hossam, Fall2025, 84, Gen(215), Gen(216));
            b.Take(hossam, Spring2026, 86, Gen(217), CSE361);
            b.Register(hossam, gen201);
            b.Register(hossam, small);

            var dina = S(108, "20250108", "Dina Magdy", 2025, DrMona,
                "art. 2: science track, hasn't passed MTH102, so no level 2 courses; art. 3: already changed program twice", s =>
                {
                    s.SecondaryTrack = SecondaryTrack.Science;
                    s.ProgramChanges = 2;
                });
            b.Take(dina, Fall2025, 85, MTH101, CSE101, HUM101);
            b.Take(dina, Spring2026, 82, CSE102, CSE102L);
            b.Take(dina, Spring2026, 50, MTH102);
            b.Register(dina, b.Section(MTH102, Fall2026, "02"), retake: true, cap: LetterGrade.BPlus);

            var ali = S(109, "20250109", "Ali Hassan", 2025, EngOmar,
                "art. 1: auditing student - GPA 0.67 but no warnings, not counted for non-registration or the ranking", s => s.IsAuditor = true);
            b.Take(ali, Fall2025, 50, MTH101);
            b.Take(ali, Fall2025, 62, CSE101);
            b.Take(ali, Spring2026, 61, CSE102);

            // ---------------------------------------------------------------- Art. 20: study period
            var sherif = S(110, "20160110", "Sherif Mounir", 2016, EngOmar,
                "art. 20: admitted 2016, 21 regular semesters without graduating - dismissed (the maximum is 20)");
            var sherifCourses = new[] { MTH101, CSE101, MTH102, CSE102, CSE201, CSE221, MTH201 }.Concat(Gens(203, 225)).ToArray();
            for (var i = 0; i < 15; i++)
            {
                var sem = i % 2 == 0 ? Fall(2016 + i / 2) : Spring(2017 + i / 2);
                b.Take(sherif, sem, 74, sherifCourses[i * 2], sherifCourses[i * 2 + 1]);
            }

            var nadia = S(111, "20160111", "Nadia Samy", 2016, DrMona,
                "art. 20: admitted 2016 but the board suspended Fall 2019 and Spring 2020, so 19 regular semesters count; also suspended for Spring 2027");
            var nadiaCourses = new[] { MTH101, CSE101, HUM101, MTH102, CSE102, CSE102L, CSE201, CSE221, MTH201, CSE361, CSE351, Gen(201), Gen(202) }
                .Concat(Gens(203, 225)).ToArray();
            var nadiaSemesters = new[] { Fall(2016), Spring(2017), Fall(2017), Spring(2018), Fall(2018), Spring(2019) }
                .Concat(Enumerable.Range(2020, 5).SelectMany(y => new[] { Fall(y), Spring(y + 1) }).Where(id => id <= Spring(2025)))
                .Concat(new[] { Fall2025, Spring2026 }).ToArray();
            for (var i = 0; i < nadiaSemesters.Length; i++)
                b.Take(nadia, nadiaSemesters[i], 80, nadiaCourses[i * 2], nadiaCourses[i * 2 + 1]);
            b.Register(nadia, b.Section(Gen(226), Fall2026));
            db.StudentSuspensions.AddRange(
                new StudentSuspension { StudentId = nadia.Id, SemesterId = Fall(2019), Reason = "Military service.", ApprovedAt = At(2019, 9, 1), ApprovedBy = "registrar" },
                new StudentSuspension { StudentId = nadia.Id, SemesterId = Spring(2020), Reason = "Military service.", ApprovedAt = At(2019, 9, 1), ApprovedBy = "registrar" },
                new StudentSuspension { StudentId = nadia.Id, SemesterId = Spring2027, Reason = "Family circumstances.", ApprovedAt = At(2026, 11, 28), ApprovedBy = "registrar" });

            // ---------------------------------------------------------------- Arts. 12 and 28: graduates, rating, honours and the ranking
            var mahmoud = S(112, "20190112", "Mahmoud Adel", 2019, DrMona,
                "arts. 12/28: graduated in 4 years with every level very good and no F - Excellent, honours, first in the ranking",
                s => s.Status = StudentStatus.Graduated);
            b.Take(mahmoud, Fall(2019), 95, MTH101, CSE101, HUM101, Gen(203), Gen(204), Gen(205));
            b.Take(mahmoud, Spring(2020), 94, MTH102, CSE102, CSE102L, Gen(206), Gen(207), Gen(208));
            b.Take(mahmoud, Fall(2020), 93, CSE201, CSE221, MTH201, Gen(209), Gen(210), Gen(211));
            b.Take(mahmoud, Spring(2021), 95, Gens(212, 217));
            b.Take(mahmoud, Fall(2021), 94, CSE351, Gen(218), Gen(219), Gen(220), Gen(221), Gen(222));
            b.Take(mahmoud, Spring(2022), 96, CSE399, CSE361, Gen(223), Gen(224), Gen(225), Gen(226), Gen(227));
            b.Take(mahmoud, Fall(2022), 93, Gen(201), Gen(202), Gen(228), Gen(229), Gen(230), Gen(231));
            b.Take(mahmoud, Spring(2023), 97, CSE499, Gen(232), Gen(233), Gen(234), Gen(235));

            var heba = S(113, "20180113", "Heba Ramzy", 2018, EngOmar,
                "arts. 12/28: graduated after 5 years and failed GEN210 once - Very good, no honours, second in the ranking",
                s => s.Status = StudentStatus.Graduated);
            b.Take(heba, Fall(2018), 86, MTH101, CSE101, HUM101, Gen(203), Gen(204));
            b.Take(heba, Spring(2019), 84, MTH102, CSE102, CSE102L, Gen(205), Gen(206));
            b.Take(heba, Fall(2019), 85, CSE201, CSE221, MTH201);
            b.Take(heba, Fall(2019), 52, Gen(210));
            b.Take(heba, Spring(2020), 86, Gen(207), Gen(208), Gen(209));
            b.Take(heba, Spring(2020), 85, new[] { Gen(210) }, retake: true, cap: LetterGrade.BPlus);
            b.Take(heba, Fall(2020), 84, Gens(211, 214));
            b.Take(heba, Spring(2021), 85, CSE351, Gen(215), Gen(216), Gen(217));
            b.Take(heba, Fall(2021), 86, CSE399, CSE361, Gen(218), Gen(219), Gen(220));
            b.Take(heba, Spring(2022), 84, Gen(201), Gen(202), Gen(221), Gen(222), Gen(223));
            b.Take(heba, Fall(2022), 85, Gens(224, 229));
            b.Take(heba, Spring(2023), 86, CSE499, Gen(230), Gen(231), Gen(232), Gen(233), Gen(234), Gen(235));

            // ---------------------------------------------------------------- Art. 11: not registering
            var mona = S(114, "20240114", "Mona Ezz", 2024, DrMona,
                "art. 11: didn't register for Fall 2026 - issuing the warnings for Fall 2026 warns her (and Mariam 20220001)");
            b.Take(mona, Fall(2024), 82, MTH101, CSE101, HUM101);
            b.Take(mona, Spring(2025), 83, MTH102, CSE102, CSE102L);
            b.Take(mona, Fall2025, 81, CSE201, MTH201);
            b.Take(mona, Spring2026, 80, CSE221, Gen(215));

            var khaled = S(115, "20240115", "Khaled Wael", 2024, EngOmar,
                "art. 11: warned for not registering in Spring 2026; GPA under 2, so 15 hours at most; " +
                "art. 18: absent 4 of 15 weeks in CSE221, barred from the final");
            b.Take(khaled, Fall(2024), 65, MTH101);
            b.Take(khaled, Fall(2024), 70, CSE101);
            b.Take(khaled, Fall(2024), 62, HUM101);
            b.Take(khaled, Spring(2025), 66, MTH102);
            b.Take(khaled, Spring(2025), 72, CSE102);
            b.Take(khaled, Fall2025, 70, CSE201);
            b.Take(khaled, Fall2025, 74, Gen(210));
            db.NonRegistrationWarnings.Add(new NonRegistrationWarning { StudentId = khaled.Id, SemesterId = Spring2026, IssuedAt = At(2026, 2, 22), IssuedBy = "registrar" });
            var barred = b.Register(khaled, cse221b);
            barred.ExamBarred = true;
            for (var week = 1; week <= 4; week++)
                barred.Absences.Add(new AttendanceRecord { Week = week, RecordedAt = new DateTimeOffset(2026, 9, 20, 10, 0, 0, Cairo).AddDays(7 * (week - 1)) });
            enrollments["KhaledBarred"] = barred.Id;
            b.Register(khaled, small);

            // ---------------------------------------------------------------- Arts. 19 and 20: warnings, retake caps, improvement, waivers, final chance
            var adel = S(116, "20240116", "Adel Yousry", 2024, EngOmar,
                "art. 20: 3 warnings in a row at level 1 - final warning; GPA under 1, so 12 hours at most; " +
                "art. 19: failed MTH101 twice, so a third attempt is capped at C+");
            b.Take(adel, Fall(2024), 45, MTH101);
            b.Take(adel, Fall(2024), 61, CSE101);
            b.Take(adel, Fall(2024), 50, HUM101);
            b.Take(adel, Spring(2025), 40, new[] { MTH101 }, retake: true, cap: LetterGrade.BPlus);
            b.Take(adel, Spring(2025), 62, CSE102);
            b.Take(adel, Fall2025, 61, new[] { HUM101 }, retake: true, cap: LetterGrade.BPlus);
            b.Take(adel, Spring2026, 55, Gen(211));
            b.Take(adel, Spring2026, 61, CSE102L);
            b.Register(adel, gen201);

            var fady = S(117, "20240117", "Fady Louis", 2024, DrMona,
                "art. 19: already retook 9 hours to improve grades (MTH101, CSE101, MTH102) - improving CSE102 is refused");
            b.Take(fady, Fall(2024), 70, MTH101, CSE101);
            b.Take(fady, Fall(2024), 72, HUM101);
            b.Take(fady, Spring(2025), 85, new[] { MTH101 }, retake: true);
            b.Take(fady, Spring(2025), 82, new[] { CSE101 }, retake: true);
            b.Take(fady, Spring(2025), 70, MTH102, CSE102);
            b.Take(fady, Fall2025, 80, new[] { MTH102 }, retake: true);
            b.Take(fady, Fall2025, 80, CSE102L);
            b.Take(fady, Spring2026, 76, CSE201, CSE221);
            b.Register(fady, mth201b);

            var noha = S(118, "20240118", "Noha Saeed", 2024, DrMona,
                "art. 16: took CSE102 under a waiver without CSE101, which she hasn't passed - the CSE102 pass is held; retaking CSE101 a third time (capped at C+)");
            b.Take(noha, Fall(2024), 80, MTH101);
            b.Take(noha, Fall(2024), 50, CSE101);
            b.Take(noha, Fall(2024), 78, HUM101);
            b.Take(noha, Spring(2025), 55, new[] { CSE101 }, retake: true, cap: LetterGrade.BPlus);
            b.Take(noha, Spring(2025), 84, CSE102);
            b.Take(noha, Spring(2025), 75, MTH102);
            b.Take(noha, Fall2025, 80, Gen(212), Gen(213));
            b.Take(noha, Spring2026, 77, MTH201, Gen(214));
            b.Register(noha, b.Section(CSE101, Fall2026, "02"), retake: true, cap: LetterGrade.CPlus);
            db.PrerequisiteWaivers.Add(new PrerequisiteWaiver
            {
                StudentId = noha.Id, CourseId = CSE102, RequiredCourseId = CSE101,
                Reason = "Board decision: may take CSE102 with her CSE101 retake.", GrantedAt = At(2025, 1, 20), GrantedBy = "registrar"
            });

            var samar = S(119, "20220119", "Samar Lotfy", 2022, EngOmar,
                "art. 20: dismissed after 6 warnings with 122 of 136 hours (over 80%); the board gave a final chance from Fall 2026 - final warning",
                s => s.FinalChanceFromSemesterId = Fall2026);
            b.Take(samar, Fall(2022), 75, MTH101, CSE101, HUM101, Gen(203), Gen(204));
            var samarCourses = new[] { MTH102, CSE102, CSE201, CSE221, MTH201, CSE361 }.Concat(Gens(205, 234)).ToArray();
            var samarSemesters = new[] { Spring(2023), Fall(2023), Spring(2024), Fall(2024), Spring(2025), Fall2025 };
            for (var i = 0; i < samarSemesters.Length; i++)
                b.Take(samar, samarSemesters[i], 62, samarCourses.Skip(i * 6).Take(6).ToArray());
            b.Register(samar, b.Section(Gen(235), Fall2026));

            db.SaveChanges();
            world.UpdateEnrolledCounts();

            return new Built(students.Values.Order().ToList(), students,
                new Dictionary<string, int>
                {
                    ["Draft3"] = draft3.Id, ["Training"] = training.Id, ["Project"] = project.Id, ["Small"] = small.Id,
                    ["Hybrid"] = hybrid.Id, ["NoClash"] = noClash.Id, ["TaSection"] = taSection.Id
                },
                enrollments);
        }

        private static DateTimeOffset At(int year, int month, int day) => new(year, month, day, 10, 0, 0, Cairo);

        /// <summary>Adds sections, enrollments and students with stable ids.</summary>
        private sealed class Builder
        {
            private static readonly (DayOfWeek Day, int Hour)[] Slots =
                new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday }
                    .SelectMany(d => new[] { (d, 14), (d, 16) })
                    .Concat(new[] { 8, 10, 12, 14, 16 }.Select(h => (DayOfWeek.Saturday, h)))
                    .ToArray();

            private readonly AppDbContext db;
            private readonly Dictionary<(int CourseId, int SemesterId, string Code), Section> sections = new();
            private readonly Dictionary<int, int> slotsUsed = new();
            private Dictionary<int, Course> courses = new();
            private Dictionary<int, Semester> semesters = new();
            private int nextSection = 101, nextMeeting = 101, nextEnrollment = 1001;

            public static Dictionary<int, string> StudentNotes { get; } = new();
            public static Dictionary<int, string> SectionNotesStatic { get; } = new();

            public Builder(AppDbContext db)
            {
                this.db = db;
                foreach (var s in db.Sections.ToList())
                    sections[(s.CourseId, s.SemesterId, s.Code)] = s;
                StudentNotes.Clear();
                SectionNotesStatic.Clear();
            }

            public void LoadCatalog()
            {
                courses = db.Courses.ToDictionary(c => c.Id);
                semesters = db.Semesters.ToDictionary(s => s.Id);
            }

            public void AddSemester(int id, Term term, int year)
            {
                var start = term == Term.Fall ? new DateOnly(year, 9, 20) : new DateOnly(year, 2, 8);
                db.Semesters.Add(new Semester
                {
                    Id = id, Name = $"{term} {year}", Term = term, Year = year, StartDate = start,
                    EndDate = term == Term.Fall ? new DateOnly(year + 1, 1, 20) : new DateOnly(year, 6, 10),
                    RegistrationStart = term == Term.Fall ? new DateOnly(year, 9, 1) : new DateOnly(year, 1, 25),
                    RegistrationEnd = term == Term.Fall ? new DateOnly(year, 9, 25) : new DateOnly(year, 2, 12),
                    AddDropDeadline = term == Term.Fall ? new DateOnly(year, 10, 2) : new DateOnly(year, 2, 19),
                    WithdrawDeadline = CalendarPolicy.EndOfWeek(start, CalendarPolicy.WithdrawLastWeek)
                });
            }

            /// <summary>The section of a course in a semester; a new one is added when missing. Current and future sections meet once a week.</summary>
            public Section Section(int courseId, int semesterId, string code = "01", GradeStatus? status = null, int instructorId = DrMona,
                int minimum = 0, string? note = null, Action<Section>? setup = null)
            {
                if (sections.TryGetValue((courseId, semesterId, code), out var existing))
                    return existing;

                var semester = semesters[semesterId];
                var current = semester.EndDate >= DateOnly.FromDateTime(Now.UtcDateTime);
                var section = new Section
                {
                    Id = nextSection++, CourseId = courseId, SemesterId = semesterId, Code = code, Capacity = 40, MinimumEnrollment = minimum,
                    GradeStatus = status ?? (current ? GradeStatus.NotEntered : GradeStatus.Published)
                };
                if (current)
                {
                    slotsUsed.TryGetValue(semesterId, out var used);
                    var (day, hour) = Slots[used];
                    slotsUsed[semesterId] = used + 1;
                    section.Meetings.Add(new SectionMeeting
                    {
                        Id = nextMeeting++, Type = MeetingType.Lecture, Day = day, StartTime = new TimeOnly(hour, 0), EndTime = new TimeOnly(hour + 2, 0),
                        RoomId = used % 2 == 0 ? 2 : 3, InstructorId = instructorId
                    });
                }
                setup?.Invoke(section);
                db.Sections.Add(section);
                sections[(courseId, semesterId, code)] = section;
                if (note != null)
                    SectionNotesStatic[section.Id] = note;
                return section;
            }

            public Student Student(int id, string number, string name, int admissionYear, int advisorId, string note)
            {
                var student = new Student
                {
                    Id = id, StudentNumber = number, FullName = name,
                    Email = name.ToLowerInvariant().Replace(' ', '.') + "@student.example.edu",
                    DateOfBirth = new DateOnly(admissionYear - 18, id % 12 + 1, id % 27 + 1),
                    ProgramId = 1, AdvisorId = advisorId, AdmissionYear = admissionYear
                };
                db.Students.Add(student);
                StudentNotes[id] = note;
                return student;
            }

            private Enrollment New(Student student, Section section, EnrollmentStatus status)
            {
                var semester = semesters[section.SemesterId];
                var requested = new DateTimeOffset(semester.RegistrationStart.ToDateTime(new TimeOnly(10, 0)), Cairo).AddMinutes(student.Id - 100);
                var e = new Enrollment
                {
                    Id = nextEnrollment++, StudentId = student.Id, SectionId = section.Id, Status = status,
                    RequestedAt = requested, DecidedAt = requested.AddDays(1)
                };
                db.Enrollments.Add(e);
                return e;
            }

            private void Marks(Enrollment e, Course course, decimal total)
            {
                static decimal R(decimal x) => Math.Round(x, MidpointRounding.AwayFromZero);
                e.Midterm = R(total * 0.2m);
                if (course.HasPracticalExam)
                {
                    e.PracticalExam = R(total * 0.1m);
                    e.Coursework = R(total * 0.1m);
                }
                else
                {
                    e.Coursework = R(total * 0.2m);
                }
                e.Final = total - e.Midterm - e.Coursework - (e.PracticalExam ?? 0m);
            }

            /// <summary>Completed courses of a finished semester, all with the same total out of 100.</summary>
            public void Take(Student student, int semesterId, decimal total, params int[] courseIds) => Take(student, semesterId, total, courseIds, false, null);

            public void Take(Student student, int semesterId, decimal total, int[] courseIds, bool retake, LetterGrade? cap = null)
            {
                foreach (var courseId in courseIds)
                {
                    var course = courses[courseId];
                    var e = New(student, Section(courseId, semesterId), EnrollmentStatus.Completed);
                    e.IsRetake = retake;
                    e.GradeCap = cap;
                    Marks(e, course, total);
                    GradingService.Calculate(e, course);
                }
            }

            /// <summary>A final missed with an accepted excuse (art. 17): I until the make-up final.</summary>
            public Enrollment Incomplete(Student student, Section section, decimal midterm, decimal coursework)
            {
                var semester = semesters[section.SemesterId];
                var e = New(student, section, section.GradeStatus == GradeStatus.Published ? EnrollmentStatus.Completed : EnrollmentStatus.Registered);
                e.Midterm = midterm;
                e.Coursework = coursework;
                e.MissedFinalExcused = true;
                e.IncompleteDeadline = IncompletePolicy.Deadline(semester.Term, semester.Year);
                GradingService.Calculate(e, courses[section.CourseId]);
                return e;
            }

            public Enrollment Register(Student student, Section section, decimal? midterm = null, decimal? coursework = null, decimal? final = null,
                bool retake = false, LetterGrade? cap = null)
            {
                var e = New(student, section, EnrollmentStatus.Registered);
                e.Midterm = midterm;
                e.Coursework = coursework;
                e.Final = final;
                e.IsRetake = retake;
                e.GradeCap = cap;
                GradingService.Calculate(e, courses[section.CourseId]);
                return e;
            }

            public TransferCredit Transfer(Student student, int courseId, string institution, string originalCourse, decimal mark) => new()
            {
                StudentId = student.Id, CourseId = courseId, Institution = institution, OriginalCourse = originalCourse, Mark = mark,
                Letter = GradingPolicy.Calculate(mark).Letter, Reason = "Academic clearing approved by the board.",
                ApprovedAt = new DateTimeOffset(student.AdmissionYear, 9, 10, 10, 0, 0, Cairo), ApprovedBy = "registrar"
            };
        }
        #endregion

        #region Checks through the services
        private static async Task CheckScenariosAsync(World world, Built built)
        {
            int Id(string name) => built.Students[name];
            var records = world.Service<IAcademicRecordService>();
            var registrar = world.Service<IRegistrarService>();

            async Task<DegreeAuditDto> Audit(string name) => (await world.Service<IAcademicRecordService>().GetDegreeAuditAsync(Id(name))).Value!;
            async Task<RegistrationSummaryDto> Summary(string name, int semesterId) =>
                (await world.Service<IRegistrationService>().GetSummaryAsync(Id(name), semesterId)).Value!;
            async Task<IReadOnlyList<string>> Reasons(string name, int sectionId) =>
                (await world.Service<IRegistrationService>().GetAvailableSectionsAsync(Id(name), Spring2027)).Value!
                    .Single(s => s.Section.Id == sectionId).Reasons;
            async Task<Student> Student(string name)
            {
                using var db = world.NewContext();
                var id = Id(name);
                return await db.Students.AsNoTracking().SingleAsync(s => s.Id == id);
            }

            // Art. 13 and 14: minimum load.
            var under = (await registrar.GetUnderMinimumLoadAsync(Spring2027)).Value!;
            Assert.Contains(under, u => u.StudentId == Id("Omar") && u.RegisteredHours == 3 && u.MinimumHours == 9);
            Assert.DoesNotContain(under, u => u.StudentId == Id("Laila"));
            // Art. 14: on 6 Dec Fall 2026 withdrawals are closed (end of week 7 was 6 Nov); in week 7 the minimum load decides.
            var late = await world.Service<IRegistrationService>().DropAsync(Id("Omar"), built.Enrollments["OmarWithdraw"]);
            Assert.Contains("deadline", late.Message);
            world.Clock.Now = WeekSeven;
            var withdraw = await world.Service<IRegistrationService>().DropAsync(Id("Omar"), built.Enrollments["OmarWithdraw"]);
            Assert.Equal(ResultStatus.Invalid, withdraw.Status);
            Assert.Contains("minimum is 9", withdraw.Message);
            Assert.True((await world.Service<IRegistrationService>().DropAsync(Id("Laila"), built.Enrollments["LailaWithdraw"])).Succeeded);
            world.Clock.Now = Now;
            Assert.Equal(9, (await Summary("Omar", Summer2026)).MaximumHours);   // GPA 3 or more: 9 in summer

            // Art. 17: incompletes.
            var third = await registrar.RecordMissedFinalAsync(built.Enrollments["RanaThird"],
                new MissedFinalRequest { ExamDate = new(2026, 12, 5), ExcuseSubmittedOn = new(2026, 12, 6), Reason = "Hospital report." });
            Assert.Equal(ResultStatus.Conflict, third.Status);
            var makeup = await world.Service<IRegistrarService>().RecordMakeupFinalAsync(built.Enrollments["RanaMakeup"],
                new MakeupFinalRequest { Final = 50, Reason = "Make-up final." });
            Assert.True(makeup.Succeeded, makeup.Message);
            Assert.Equal("B", makeup.Value!.Letter);   // 16 + 15 + 50 = 81
            var lowCoursework = await world.Service<IRegistrarService>().RecordMissedFinalAsync(built.Enrollments["TamerMissedFinal"],
                new MissedFinalRequest { ExamDate = new(2026, 12, 5), ExcuseSubmittedOn = new(2026, 12, 6), Reason = "Hospital report." });
            Assert.Equal("W", lowCoursework.Value!.Letter);
            Assert.Equal(1, (await world.Service<IRegistrarService>().ExpireIncompletesAsync()).Expired);

            // Arts. 21 and 22: pass/fail and hours passed.
            Assert.DoesNotContain(await Reasons("Mostafa", built.Sections["Training"]), r => r.Contains("hours passed"));
            Assert.Contains(await Reasons("Mostafa", built.Sections["Project"]), r => r.Contains("needs 96 credit hours"));
            var yaraTranscript = (await records.GetTranscriptAsync(Id("Yara"))).Value!;
            Assert.Contains(yaraTranscript.Semesters.SelectMany(s => s.Courses), c => c.CourseCode == "CSE399" && c.Letter == "NP");

            // Art. 13: the semester a student can graduate in allows 21 hours; art. 3: no transfer after 75%; art. 26: final exam clash.
            Assert.Equal(21, (await Summary("Yara", Spring2027)).MaximumHours);
            Assert.DoesNotContain(await Reasons("Yara", built.Sections["Project"]), r => r.Contains("hours"));
            Assert.Contains(await Reasons("Yara", built.Sections["Hybrid"]), r => r.Contains("Final exam clashes with the final exam of CSE351"));
            Assert.DoesNotContain(await Reasons("Yara", built.Sections["NoClash"]), r => r.Contains("Final exam"));
            var refused = await registrar.AddTransferCreditAsync(Id("Yara"),
                new TransferCreditRequest { CourseId = Gen(240), Institution = "Helwan University", OriginalCourse = "GS 240", Mark = 80, Reason = "Clearing." }, "registrar");
            Assert.Equal(ResultStatus.Invalid, refused.Status);

            // Arts. 1-3.
            var hossam = await Audit("Hossam");
            Assert.Contains(hossam.MandatoryCourses, c => c.CourseCode == "MTH101" && c.Status == "Transferred");
            Assert.True((await world.Service<IRegistrarService>().AddTransferCreditAsync(Id("Hossam"),
                new TransferCreditRequest { CourseId = Gen(240), Institution = "Ain Shams University", OriginalCourse = "GS 240", Mark = 80, Reason = "Clearing." }, "registrar")).Succeeded);
            Assert.Contains(await Reasons("Dina", 17), r => r.Contains("science track"));
            var dina = await Student("Dina");
            var change = await world.Service<IPeopleService>().UpdateStudentAsync(dina.Id, new StudentRequest
            {
                StudentNumber = dina.StudentNumber, FullName = dina.FullName, Email = dina.Email, ProgramId = 2, AdvisorId = dina.AdvisorId,
                AdmissionYear = dina.AdmissionYear, SecondaryTrack = dina.SecondaryTrack
            });
            Assert.Equal(ResultStatus.Conflict, change.Status);
            var ali = await Student("Ali");
            Assert.True(ali.CumulativeGpa < 1m && ali.Standing == AcademicStanding.Good && ali.WarningCount == 0);
            Assert.Contains((await Audit("Ali")).OutstandingRequirements, r => r.StartsWith("Auditing"));

            // Art. 20: study period.
            var sherif = await Student("Sherif");
            Assert.Equal(StudentStatus.Dismissed, sherif.Status);
            Assert.Equal(21, (await Audit("Sherif")).RegularSemestersElapsed);
            Assert.Equal(StudentStatus.Active, (await Student("Nadia")).Status);
            Assert.Equal(19, (await Audit("Nadia")).RegularSemestersElapsed);
            Assert.Contains((await world.Service<IRegistrationService>().GetAvailableSectionsAsync(Id("Nadia"), Spring2027)).Value!.First().Reasons,
                r => r.Contains("suspended"));

            // Arts. 12 and 28: graduates.
            var mahmoud = await Audit("Mahmoud");
            Assert.True(mahmoud.EligibleToGraduate, string.Join(" ", mahmoud.OutstandingRequirements));
            Assert.True(mahmoud.HonoursEligible, string.Join(" ", mahmoud.HonoursNotes));
            Assert.Equal("Excellent", mahmoud.Rating);
            var heba = await Audit("Heba");
            Assert.True(heba.EligibleToGraduate, string.Join(" ", heba.OutstandingRequirements));
            Assert.False(heba.HonoursEligible);
            Assert.Contains(heba.HonoursNotes, n => n.Contains("Failed"));
            Assert.Contains(heba.HonoursNotes, n => n.Contains("more than 4 years"));
            var ranking = (await registrar.GetRankingAsync(1)).Value!;
            Assert.Equal(new[] { Id("Mahmoud"), Id("Heba") }, ranking.Select(r => r.StudentId));
            Assert.Equal(7, (await Audit("Omar")).MinimumRegularSemesters);
            Assert.Contains((await Audit("Omar")).OutstandingRequirements, r => r.StartsWith("Regular semesters of study: 2"));

            // Art. 11: not registering.
            var warned = (await world.Service<IRegistrarService>().IssueNonRegistrationWarningsAsync(Fall2026, "registrar")).Value!;
            Assert.Equal(new[] { "20220001", "20240114" }, warned.Select(w => w.StudentNumber).Order());
            var khaled = await Student("Khaled");
            Assert.InRange(khaled.CumulativeGpa, 1m, 1.99m);
            Assert.Equal(15, (await Summary("Khaled", Spring2027)).MaximumHours);
            Assert.Contains((await records.GetTranscriptAsync(Id("Khaled"))).Value!.Semesters, s => s.NotRegistered);
            using (var db = world.NewContext())
                Assert.True((await db.Enrollments.SingleAsync(e => e.Id == built.Enrollments["KhaledBarred"])).ExamBarred);

            // Arts. 19 and 20.
            var adel = await Student("Adel");
            Assert.Equal(AcademicStanding.FinalWarning, adel.Standing);
            Assert.Equal(12, (await Summary("Adel", Spring2027)).MaximumHours);
            var retake = await world.Service<IRegistrationService>().EnrollAsync(Id("Adel"), new EnrollRequest { SectionId = 18 });
            Assert.True(retake.Succeeded, retake.Message);
            using (var db = world.NewContext())
                Assert.Equal(LetterGrade.CPlus, (await db.Enrollments.SingleAsync(e => e.Id == retake.Value!.Enrollment.Id)).GradeCap);
            var improve = await world.Service<IRegistrationService>().EnrollAsync(Id("Fady"), new EnrollRequest { SectionId = 15, IsRetake = true });
            Assert.False(improve.Succeeded);
            Assert.Contains("9", improve.Message);
            Assert.Contains((await Audit("Noha")).MandatoryCourses, c => c.CourseCode == "CSE102" && c.Status == "PendingPrerequisite");
            var samar = await Student("Samar");
            Assert.Equal(AcademicStanding.FinalWarning, samar.Standing);
            Assert.Equal(StudentStatus.Active, samar.Status);
            Assert.True(samar.WarningCount >= 6);
            Assert.True(AcademicStandingPolicy.EligibleForFinalChance(samar.EarnedCreditHours, 136));

            // Art. 8: cancelling a small section.
            var cancelled = await world.Service<IRegistrarService>().CancelSectionAsync(built.Sections["Small"], new CancelSectionRequest { Reason = "Only 2 students." });
            Assert.True(cancelled.Succeeded, cancelled.Message);
        }
        #endregion

        #region Writing the script
        private static string Render(World world, Built built)
        {
            using var db = world.NewContext();
            var sql = new StringBuilder();
            var header = Header.Replace("\r\n", "\n");
            foreach (var (name, id) in built.Enrollments.Concat(built.Sections))
                header = header.Replace("{" + name + "}", id.ToString(Inv));
            header = header.Replace("{KhaledWarning}",
                db.NonRegistrationWarnings.Single(w => w.StudentId == built.Students["Khaled"]).Id.ToString(Inv));
            Assert.DoesNotMatch(@"\{[A-Za-z]+\}", header);
            sql.Append(header);

            var studentNotes = Builder.StudentNotes;
            var sectionNotes = Builder.SectionNotesStatic;

            Insert(sql, db, "Semesters (the years before Fall 2025, and Summer 2026)", db.Semesters.Where(s => s.Id >= 101).OrderBy(s => s.StartDate).ToList());
            Insert(sql, db, "Instructors (a teaching assistant)", db.Instructors.Where(i => i.Id >= TaSara).ToList());
            Insert(sql, db, "Courses (general electives)", db.Courses.Where(c => c.Id >= 101).OrderBy(c => c.Id).ToList());
            Insert(sql, db, "StudyPlanCourses (GEN201 and GEN202 count as CS electives)", db.StudyPlanCourses.Where(p => p.CourseId >= 101).ToList());
            Insert(sql, db, "Students (GPA, hours, standing and warnings as the API calculates them)",
                db.Students.Where(s => s.Id >= 101).OrderBy(s => s.Id).ToList(), s => studentNotes[s.Id]);
            Insert(sql, db, "Sections", db.Sections.Where(s => s.Id >= 101).OrderBy(s => s.Id).ToList(),
                s => sectionNotes.TryGetValue(s.Id, out var n) ? n : null);
            Insert(sql, db, "SectionMeetings (Day: 0 = Sunday ... 6 = Saturday; afternoons and Saturdays, so nothing clashes)",
                db.SectionMeetings.Where(m => m.Id >= 101).OrderBy(m => m.Id).ToList());
            Insert(sql, db, "Enrollments", db.Enrollments.Where(e => e.Id >= 1001).OrderBy(e => e.Id).ToList());
            Insert(sql, db, "AttendanceRecords (Khaled: 4 of 15 weeks absent in CSE221)",
                db.AttendanceRecords.Where(a => a.EnrollmentId >= 1001).OrderBy(a => a.EnrollmentId).ThenBy(a => a.Week).ToList());
            Insert(sql, db, "SemesterRecords",
                db.SemesterRecords.Where(r => r.StudentId >= 101).ToList().OrderBy(r => r.StudentId).ThenBy(r => r.SemesterId < 100 ? r.SemesterId + 1000 : r.SemesterId).ToList());
            Insert(sql, db, "PrerequisiteWaivers", db.PrerequisiteWaivers.Where(w => w.StudentId >= 101).OrderBy(w => w.Id).ToList());
            Insert(sql, db, "StudentSuspensions", db.StudentSuspensions.Where(x => x.StudentId >= 101).OrderBy(x => x.Id).ToList());
            Insert(sql, db, "TransferCredits", db.TransferCredits.Where(t => t.StudentId >= 101).OrderBy(t => t.Id).ToList());
            Insert(sql, db, "NonRegistrationWarnings", db.NonRegistrationWarnings.Where(w => w.StudentId >= 101).OrderBy(w => w.Id).ToList());
            Insert(sql, db, "MinimumLoadExceptions", db.MinimumLoadExceptions.Where(x => x.StudentId >= 101).OrderBy(x => x.Id).ToList());

            sql.Append("""

                /* ---------------------------------------------------------------- Seats taken in every section */
                UPDATE dbo.Sections SET EnrolledCount = (SELECT COUNT(*) FROM dbo.Enrollments e
                    WHERE e.SectionId = dbo.Sections.Id AND e.Status IN (N'PendingApproval', N'Registered', N'Completed'));

                """.Replace("\r\n", "\n"));

            // Sign-in accounts, as in sample-data.sql (password Test@12345).
            var users = db.Students.Where(s => s.Id >= 101).OrderBy(s => s.Id).ToList()
                .Select(s => (Id: "user-s" + s.Id, s.FullName, StudentId: (int?)s.Id, InstructorId: (int?)null, UserName: s.StudentNumber, s.Email))
                .Prepend(("user-sara", "Eng. Sara Hamdy", null, TaSara, "ta.sara", "sara.hamdy@uni.example.edu")).ToList();
            sql.Append($"""

                {UsersMarker} (password for all: Test@12345) */
                DECLARE @hash nvarchar(max) = N'AQAAAAIAAYagAAAAEHoc2A/D4bxRLLmcEGof0VQWTnOBUHMcWhReqmZe78X+fMdJiyOrFYKj2w4oz567Tg==';

                INSERT dbo.AspNetUsers (Id, DisplayName, StudentId, InstructorId, ExternalSubject, UserName, NormalizedUserName, Email, NormalizedEmail,
                                        EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled,
                                        LockoutEnd, LockoutEnabled, AccessFailedCount)
                SELECT v.Id, v.DisplayName, v.StudentId, v.InstructorId, NULL, v.UserName, UPPER(v.UserName), v.Email, UPPER(v.Email),
                       1, @hash, REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N''), CONVERT(nvarchar(36), NEWID()), NULL, 0, 0,
                       NULL, 1, 0
                FROM (VALUES

                """.Replace("\r\n", "\n"));
            sql.Append(string.Join(",\n", users.Select(u =>
                $" ({Lit(u.Id)}, {Lit(u.FullName)}, {Lit(u.StudentId)}, {Lit(u.InstructorId)}, {Lit(u.UserName)}, {Lit(u.Email)})")));
            sql.Append("""

                ) v(Id, DisplayName, StudentId, InstructorId, UserName, Email)
                WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers u WHERE u.NormalizedUserName = UPPER(v.UserName) OR u.NormalizedEmail = UPPER(v.Email));

                INSERT dbo.AspNetUserRoles (UserId, RoleId)
                SELECT u.Id, r.Id
                FROM dbo.AspNetUsers u
                JOIN dbo.AspNetRoles r ON r.NormalizedName = CASE WHEN u.InstructorId IS NOT NULL THEN N'INSTRUCTOR' ELSE N'STUDENT' END
                WHERE (u.StudentId >= 101 OR u.InstructorId = 6)
                  AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles x WHERE x.UserId = u.Id AND x.RoleId = r.Id);

                COMMIT TRANSACTION;

                PRINT 'Bylaw scenarios loaded. Sign in with a scenario student number (or ta.sara) and the password Test@12345.';

                """.Replace("\r\n", "\n"));
            return sql.ToString();
        }

        internal const string UsersMarker = "/* ---------------------------------------------------------------- AspNetUsers and AspNetUserRoles";

        internal static void Insert<T>(StringBuilder sql, AppDbContext db, string title, IReadOnlyList<T> rows, Func<T, string?>? note = null) where T : class
        {
            if (rows.Count == 0)
                return;
            var entity = db.Model.FindEntityType(typeof(T))!;
            var table = entity.GetTableName()!;
            var columns = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => entity.FindProperty(p.Name))
                .Where(p => p != null && !(p.ClrType == typeof(byte[])))
                .Cast<IProperty>().ToList();
            var key = entity.FindPrimaryKey()!.Properties;
            var identity = key.Count == 1 && key[0].Name == "Id" && key[0].ClrType == typeof(int);

            sql.Append($"\n/* ---------------------------------------------------------------- {title} */\n");
            if (identity)
                sql.Append($"SET IDENTITY_INSERT dbo.{table} ON;\n");
            // SQL Server takes at most 1000 rows in one VALUES list.
            for (var i = 0; i < rows.Count; i++)
            {
                if (i % 500 == 0)
                    sql.Append($"INSERT dbo.{table} ({string.Join(", ", columns.Select(c => c.GetColumnName()))}) VALUES\n");
                var values = columns.Select(c => Lit(c.PropertyInfo!.GetValue(rows[i]), c));
                var comment = note?.Invoke(rows[i]);
                var last = i == rows.Count - 1 || i % 500 == 499;
                sql.Append($" ({string.Join(", ", values)}){(last ? ";" : ",")}{(comment == null ? "" : "   -- " + comment)}\n");
            }
            if (identity)
                sql.Append($"SET IDENTITY_INSERT dbo.{table} OFF;\n");
        }

        internal static string Lit(object? value, IProperty? property = null) => value switch
        {
            null => "NULL",
            string s => "N'" + s.Replace("'", "''") + "'",
            bool b => b ? "1" : "0",
            Enum e when property?.GetTypeMapping().Converter?.ProviderClrType == typeof(string) => "N'" + e + "'",
            Enum e => Convert.ToInt32(e, Inv).ToString(Inv),
            decimal d => d.ToString("0.##", Inv),
            DateOnly d => "'" + d.ToString("yyyy-MM-dd", Inv) + "'",
            TimeOnly t => "'" + t.ToString("HH:mm", Inv) + "'",
            DateTimeOffset o => "'" + o.ToString("yyyy-MM-dd'T'HH:mm:sszzz", Inv) + "'",
            int or long => Convert.ToString(value, Inv)!,
            _ => throw new NotSupportedException(value.GetType().Name)
        };

        private const string Header = """
            /* =====================================================================================
               Credit Hours System - bylaw test scenarios (SQL Server)
               -------------------------------------------------------------------------------------
               GENERATED by CHS.Tests/BylawScenarioScriptTests.cs - change the scenarios there, then run that test
               with CHS_UPDATE_SAMPLES=1 to rewrite this file. GPAs, hours, warnings and standings below were
               calculated by the API's own AcademicRecordService.

               Use only on a development or test database, never in production.

               How to load it:
                 1. Load samples/sample-data.sql first (see its header). Don't start the API in between.
                 2. Run this script against the same database.
                 3. Start the API. To start again: samples/clear-data.sql, then both scripts.

               Every new login uses the password  Test@12345 :
                 student numbers 20250101 ... 20220119 below (user name = student number), and ta.sara (teaching assistant).
                 Use admin or registrar from sample-data.sql for the registrar's steps.

               Written for 6 December 2026: Spring 2027 registration is open (until 10 Feb 2027). Fall 2026
               withdrawals closed on 6 Nov 2026, the end of week 7 (art. 14), so on a later date the two withdrawal
               checks below answer "deadline passed"; until then the minimum load decides.

               WHAT TO TRY (paths are under /api/v1; the admin dashboard and the portals show the same things)
               Student ids: Omar 101, Laila 102, Rana 103, Tamer 104, Mostafa 105, Yara 106, Hossam 107, Dina 108, Ali 109,
               Sherif 110, Nadia 111, Mahmoud 112, Heba 113, Mona 114, Khaled 115, Adel 116, Fady 117, Noha 118, Samar 119.
               -------------------------------------------------------------------------------------
               Art. 13/14  Minimum load
                 GET    semesters/4/under-minimum-load             -> Omar (3 of 9 hours) is listed; Laila is not (board exception)
                 DELETE students/101/enrollments/{OmarWithdraw}         -> by 6 Nov: Omar refused, would leave 6 hours (minimum 9)
                 DELETE students/102/enrollments/{LailaWithdraw}         -> by 6 Nov: Laila allowed (exception for Fall 2026)
                 GET    students/101/registration/119              -> Summer 2026: 9 hours at most (GPA 3 or more); Yara (106): 6
               Art. 17     Incompletes
                 POST   enrollments/{RanaMakeup}/makeup-final {"final": 50, "reason": "..."}  -> Rana's CSE102: 16 + 15 + 50 = 81, B
                 POST   enrollments/{RanaThird}/missed-final       -> Rana's GEN204: refused, already 2 incompletes in Fall 2026
                 POST   enrollments/{TamerMissedFinal}/missed-final       -> Tamer's GEN202: W (coursework 14 of 40, under 60%)
                        (body: {"examDate": "2026-12-05", "excuseSubmittedOn": "2026-12-06", "reason": "..."})
                 POST   incompletes/expire                         -> Tamer's GEN205 (deadline 2025-07-31) becomes W
               Art. 21/22  Pass/fail and hours passed before a course
                 GET    students/105/available-sections/4          -> Mostafa (72 hours): CSE399 (section {Training}) yes, CSE499 ({Project}) no (needs 96)
                 GET    students/106/transcript                    -> Yara: CSE399 NP in Summer 2026 - no GPA points, no hours
               Art. 13     GET students/106/registration/4         -> Yara (117 of 136 hours, can graduate): 21 hours; her GPA alone allows 18
               Art. 26     GET students/106/available-sections/4   -> Yara has CSE351 (final 1 Jun 2027 09:00): GEN207 ({Hybrid}, final 10:00)
                           is refused for the clash, GEN208 ({NoClash}, 11:00) is fine
               Art. 7      Section {Hybrid} (GEN207) is hybrid, 70% face to face; editing it to 50% is refused (60-70% allowed)
               Art. 8      Spring 2027 sections need 10 students: POST sections/{Small}/cancel -> GEN206's 2 students (Hossam, Khaled)
                           are dropped and notified
               Art. 3      GET students/107/degree-audit -> Hossam: MTH101 and CSE101 "Transferred"; POST students/107/transfer-credits works.
                           POST students/106/transfer-credits -> Yara: refused (over 75% of the hours)
                           PUT students/108 with programId 2 -> Dina: refused (already changed program twice)
               Art. 2      GET students/108/available-sections/4 -> Dina (science track, MTH102 not passed): CSE201 refused
               Art. 1      Ali (109) is an auditing student: GPA 0.67 but no warnings; not warned for not registering, not ranked
               Art. 20     GET students/110/degree-audit -> Sherif: 21 regular semesters since 2016 (maximum 20) - dismissed
                           GET students/111/degree-audit -> Nadia: 2 suspended semesters don't count (19 of 20); suspended for
                           Spring 2027, so she can't register
                           Samar (119): dismissed after 6 warnings with 122 hours (over 80%), final chance from Fall 2026 - final warning
                           Adel (116): 3 warnings in a row at level 1 - final warning (a 4th dismisses); GPA under 1, 12 hours at most
               Art. 19     POST students/116/enrollments {"sectionId": 18} -> Adel's third MTH101 attempt is capped at C+
                           POST students/117/enrollments {"sectionId": 15, "isRetake": true} -> Fady: refused, 9 improvement hours used
               Art. 16     GET students/118/degree-audit -> Noha took CSE102 under a waiver without CSE101: "PendingPrerequisite"
               Art. 11     POST semesters/3/non-registration-warnings -> warns Mona (114) and Mariam Tarek (6, from sample-data.sql)
                           GET students/115/transcript -> Khaled's Spring 2026 shows "not registered";
                           POST students/115/non-registration-warnings/{KhaledWarning}/excuse removes the warning
               Art. 18     Khaled missed 4 of 15 weeks of CSE221 (02): barred from the final;
                           POST enrollments/{KhaledBarred}/absence-excuse turns it into I
               Art. 12/28  GET programs/1/ranking -> 1. Mahmoud (Excellent, honours), 2. Heba (Very good; no honours: failed a course,
                           studied 10 semesters)
               TAs         Sign in as ta.sara: marks can be entered in GEN209 (section {TaSection}), POST sections/{TaSection}/grades/submit is forbidden
               Art. 28     Every degree audit shows the rating and "Regular semesters of study: n of at least 7"
               ===================================================================================== */

            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            IF NOT EXISTS (SELECT 1 FROM dbo.Students WHERE Id = 6)
                THROW 50000, 'Load samples/sample-data.sql first.', 1;
            IF EXISTS (SELECT 1 FROM dbo.Students WHERE Id = 101)
                THROW 50000, 'The scenarios are already loaded. To start again run clear-data.sql, sample-data.sql, then this script.', 1;

            BEGIN TRANSACTION;

            """;
        #endregion

        #region SQLite world
        /// <summary>The real model on in-memory SQLite (decimals as REAL so SQL can compare them), loading the T-SQL sample scripts.</summary>
        internal sealed class World : IDisposable
        {
            private readonly SqliteConnection connection;
            private readonly ServiceProvider provider;

            public World()
            {
                connection = new SqliteConnection("DataSource=:memory:");
                connection.Open();

                var services = new ServiceCollection();
                services.AddLogging(l => l.SetMinimumLevel(LogLevel.Warning));
                services.AddBusinessServices(new ConfigurationBuilder().Build());
                services.AddSingleton<TimeProvider>(Clock);
                services.AddSingleton<IOptions<AcademicOptions>>(Options.Create(new AcademicOptions()));
                services.AddSingleton<ICurrentUserAccessor, TestUser>();
                services.AddScoped<AuditSaveChangesInterceptor>();
                services.AddScoped<AppDbContext>(sp => new ScriptDbContext(new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite(connection).AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()).Options));
                provider = services.BuildServiceProvider();

                using var db = NewContext();
                db.Database.EnsureCreated();
            }

            public TestClock Clock { get; } = new() { Now = Now };

            /// <summary>Every rule of the bylaw calendar the semesters break (arts. 8, 9 and 14).</summary>
            public List<string> CalendarProblems()
            {
                using var db = NewContext();
                return db.Semesters.AsNoTracking().AsEnumerable()
                    .SelectMany(s => CalendarPolicy.Problems(s.Term, s.StartDate, s.EndDate, s.RegistrationStart, s.AddDropDeadline, s.WithdrawDeadline)
                        .Select(p => $"{s.Name}: {p}"))
                    .ToList();
            }

            public AppDbContext NewContext() => new ScriptDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

            public T Service<T>() where T : notnull => provider.CreateScope().ServiceProvider.GetRequiredService<T>();

            /// <summary>Runs a sample script, turned into SQLite: the sign-in accounts at the end are left out.</summary>
            public void Load(string script)
            {
                foreach (var marker in new[] { "/* ---------------------------------------------------------------- AspNetRoles", UsersMarker })
                {
                    var at = script.IndexOf(marker, StringComparison.Ordinal);
                    if (at >= 0)
                        script = script[..at];
                }
                var lines = script.Replace("\r\n", "\n").Split('\n')
                    .Where(l => !Regex.IsMatch(l.TrimStart(), @"^(SET |IF |THROW|BEGIN TRANSACTION|COMMIT|PRINT|DECLARE)"));
                var sql = string.Join('\n', lines);
                sql = Regex.Replace(sql, @"(?<![A-Za-z0-9_])N'", "'");
                sql = Regex.Replace(sql, @"\bINSERT (?!INTO)", "INSERT INTO ");
                sql = sql.Replace("dbo.", "");
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }

            public void UpdateEnrolledCounts()
            {
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE Sections SET EnrolledCount = (SELECT COUNT(*) FROM Enrollments e WHERE e.SectionId = Sections.Id " +
                                      "AND e.Status IN ('PendingApproval', 'Registered', 'Completed'));";
                command.ExecuteNonQuery();
            }

            public async Task RecalculateAsync(IEnumerable<int> studentIds)
            {
                foreach (var id in studentIds)
                {
                    using var scope = provider.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IAcademicRecordService>().RecalculateAsync(id);
                    await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync();
                }
                // Recalculating writes notifications and outbox rows; the script carries only the academic data.
                using var command = connection.CreateCommand();
                command.CommandText = "DELETE FROM Notifications; DELETE FROM OutboxMessages; DELETE FROM AuditLog;";
                command.ExecuteNonQuery();
            }

            public void Dispose()
            {
                provider.Dispose();
                connection.Dispose();
            }
        }

        internal sealed class ScriptDbContext : AppDbContext
        {
            public ScriptDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

            protected override void ConfigureConventions(ModelConfigurationBuilder builder)
            {
                base.ConfigureConventions(builder);
                builder.Properties<decimal>().HaveConversion<double>();
            }

            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                base.OnModelCreating(modelBuilder);
                foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
                    if (property.GetColumnType()?.Contains("max", StringComparison.OrdinalIgnoreCase) == true)
                        property.SetColumnType("TEXT");

                // The SQL Server migrations give the columns added later a default; sample-data.sql leaves them out.
                modelBuilder.Entity<Course>().Property(c => c.IsPassFail).HasDefaultValueSql("0");
                modelBuilder.Entity<Course>().Property(c => c.HasPracticalExam).HasDefaultValueSql("0");
                modelBuilder.Entity<Course>().Property(c => c.IsHumanities).HasDefaultValueSql("0");
                modelBuilder.Entity<Course>().Property(c => c.LectureHours).HasDefaultValueSql("0");
                modelBuilder.Entity<Course>().Property(c => c.ExerciseHours).HasDefaultValueSql("0");
                modelBuilder.Entity<Course>().Property(c => c.PracticalHours).HasDefaultValueSql("0");
                modelBuilder.Entity<Student>().Property(s => s.FailedAtPreviousInstitution).HasDefaultValueSql("0");
                modelBuilder.Entity<Student>().Property(s => s.Level).HasDefaultValueSql("1");
                modelBuilder.Entity<TransferCredit>().Property(t => t.FromSemesterSystem).HasDefaultValueSql("0");
                modelBuilder.Entity<Student>().Property(s => s.IsAuditor).HasDefaultValueSql("0");
                modelBuilder.Entity<Student>().Property(s => s.ProgramChanges).HasDefaultValueSql("0");
                modelBuilder.Entity<Student>().Property(s => s.WarningCount).HasDefaultValueSql("0");
                modelBuilder.Entity<Student>().Property(s => s.SecondaryTrack).HasDefaultValueSql("'Mathematics'");
                modelBuilder.Entity<Section>().Property(s => s.DeliveryMode).HasDefaultValueSql("'FaceToFace'");
                modelBuilder.Entity<Section>().Property(s => s.FinalExamOnline).HasDefaultValueSql("0");
                modelBuilder.Entity<Section>().Property(s => s.IsCancelled).HasDefaultValueSql("0");
                modelBuilder.Entity<Section>().Property(s => s.MinimumEnrollment).HasDefaultValueSql("0");
                modelBuilder.Entity<Enrollment>().Property(e => e.MissedFinalExcused).HasDefaultValueSql("0");
                modelBuilder.Entity<Enrollment>().Property(e => e.AbsenceExcused).HasDefaultValueSql("0");
                modelBuilder.Entity<StudentSemesterRecord>().Property(r => r.NotRegistered).HasDefaultValueSql("0");
                modelBuilder.Entity<StudentSemesterRecord>().Property(r => r.Warned).HasDefaultValueSql("0");
                modelBuilder.Entity<StudentSemesterRecord>().Property(r => r.Level).HasDefaultValueSql("1");
            }
        }
        #endregion
    }
}
