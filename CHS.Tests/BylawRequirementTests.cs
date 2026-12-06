using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace CHS.Tests
{
    /// <summary>The bylaw rules added for incompletes, not registering, minimum load, transfers, sections, admission and the study period.</summary>
    public class BylawRequirementTests : IDisposable
    {
        private readonly TestUniversity u = new();
        public void Dispose() => u.Dispose();

        private IRegistrarService Registrar => u.Service<IRegistrarService>();
        private IRegistrationService Registration => u.Service<IRegistrationService>();

        private Task<Result<EnrollOutcomeDto>> Enroll(int studentId, int sectionId) =>
            Registration.EnrollAsync(studentId, new EnrollRequest { SectionId = sectionId });

        private async Task RecalculateAsync(int studentId)
        {
            var scope = u.Service<IServiceProvider>();
            var records = (IAcademicRecordService)scope.GetService(typeof(IAcademicRecordService))!;
            var db = (AppDbContext)scope.GetService(typeof(AppDbContext))!;
            await records.RecalculateAsync(studentId);
            await db.SaveChangesAsync();
        }

        /// <summary>A registered Fall enrollment with the given coursework marks (midterm out of 20, coursework out of 20).</summary>
        private int AddRegistered(int studentId, int courseId, decimal midterm, decimal coursework, string code = "01")
        {
            var section = u.AddSection(courseId, u.FallId, code: code, hour: 10 + code.Length);
            using var db = u.NewContext();
            var e = new Enrollment
            {
                StudentId = studentId, SectionId = section, Status = EnrollmentStatus.Registered, RequestedAt = u.Clock.Now,
                Midterm = midterm, Coursework = coursework
            };
            db.Enrollments.Add(e);
            db.Sections.Find(section)!.EnrolledCount = 1;
            db.SaveChanges();
            return e.Id;
        }

        private static MissedFinalRequest Excuse(int daysLate = 1) =>
            new() { ExamDate = new(2026, 12, 20), ExcuseSubmittedOn = new DateOnly(2026, 12, 20).AddDays(daysLate), Reason = "Hospital stay" };

        #region Incomplete (art. 17)
        [Fact]
        public async Task MissedFinal_WithSixtyPercentCoursework_IsIncomplete_ThenMakeup()
        {
            var student = u.AddStudent("S1");
            var enrollment = AddRegistered(student, u.Math1, 16, 10); // 26 of 40 = 65 %

            var result = await Registrar.RecordMissedFinalAsync(enrollment, Excuse());
            Assert.Equal(ResultStatus.Success, result.Status);
            Assert.Equal("I", result.Value!.Letter);
            Assert.Equal(new DateOnly(2028, 7, 31), result.Value.IncompleteDeadline);

            var makeup = await Registrar.RecordMakeupFinalAsync(enrollment, new MakeupFinalRequest { Final = 50, Reason = "Make-up exam" });
            Assert.Equal(ResultStatus.Success, makeup.Status);
            Assert.Equal(76m, makeup.Value!.Total);
            Assert.Equal("B-", makeup.Value.Letter);
        }

        [Fact]
        public async Task MissedFinal_WithLowCoursework_IsW_AndFreesTheSeat()
        {
            var student = u.AddStudent("S1");
            var enrollment = AddRegistered(student, u.Math1, 10, 10); // 20 of 40 = 50 %

            var result = await Registrar.RecordMissedFinalAsync(enrollment, Excuse());

            Assert.Equal("W", result.Value!.Letter);
            using var db = u.NewContext();
            var e = db.Enrollments.Include(x => x.Section).Single(x => x.Id == enrollment);
            Assert.Equal(EnrollmentStatus.Withdrawn, e.Status);
            Assert.Equal(0, e.Section!.EnrolledCount);
        }

        [Fact]
        public async Task MissedFinal_ExcuseAfterTwoDays_IsRefused()
        {
            var student = u.AddStudent("S1");
            var enrollment = AddRegistered(student, u.Math1, 16, 10);
            Assert.Equal(ResultStatus.Invalid, (await Registrar.RecordMissedFinalAsync(enrollment, Excuse(daysLate: 3))).Status);
        }

        [Fact]
        public async Task MissedFinal_AtMostTwoIncompletesASemester()
        {
            var student = u.AddStudent("S1");
            var ids = new[] { AddRegistered(student, u.Math1, 16, 10, "01"), AddRegistered(student, u.Prog1, 16, 10, "02"), AddRegistered(student, u.Physics, 16, 10, "03") };

            Assert.Equal(ResultStatus.Success, (await Registrar.RecordMissedFinalAsync(ids[0], Excuse())).Status);
            Assert.Equal(ResultStatus.Success, (await Registrar.RecordMissedFinalAsync(ids[1], Excuse())).Status);
            Assert.Equal(ResultStatus.Conflict, (await Registrar.RecordMissedFinalAsync(ids[2], Excuse())).Status);
        }

        [Fact]
        public async Task Incomplete_NotMadeUpInTime_BecomesW()
        {
            var student = u.AddStudent("S1");
            var enrollment = AddRegistered(student, u.Math1, 16, 10);
            await Registrar.RecordMissedFinalAsync(enrollment, Excuse());

            u.Clock.Now = new DateTimeOffset(2028, 8, 1, 9, 0, 0, TimeSpan.Zero);
            Assert.Equal(ResultStatus.Conflict, (await Registrar.RecordMakeupFinalAsync(enrollment, new MakeupFinalRequest { Final = 50, Reason = "Late" })).Status);
            Assert.Equal(1, (await Registrar.ExpireIncompletesAsync()).Expired);

            using var db = u.NewContext();
            Assert.Equal(LetterGrade.W, db.Enrollments.Single(e => e.Id == enrollment).Letter);
        }
        #endregion

        #region Not registering (art. 11) and minimum load (art. 13)
        [Fact]
        public async Task NotRegistering_GivesAWarning_AndBlocksRegistration_UntilExcused()
        {
            var student = u.AddStudent("S1");
            var registered = u.AddStudent("S2");
            var auditor = u.AddStudent("S3");
            using (var db = u.NewContext())
            {
                db.Students.Find(auditor)!.IsAuditor = true;
                db.SaveChanges();
            }
            Assert.Equal(ResultStatus.Created, (await Enroll(registered, u.AddSection(u.Math1, u.FallId))).Status);

            Assert.Equal(ResultStatus.Conflict, (await Registrar.IssueNonRegistrationWarningsAsync(u.FallId, "registrar")).Status); // still add/drop
            u.Clock.Now = new DateTimeOffset(2026, 9, 16, 9, 0, 0, TimeSpan.Zero);
            var warnings = (await Registrar.IssueNonRegistrationWarningsAsync(u.FallId, "registrar")).Value!;

            var warning = Assert.Single(warnings);
            Assert.Equal(student, warning.StudentId);
            using (var db = u.NewContext())
            {
                Assert.Equal(1, db.Students.Find(student)!.WarningCount);
                Assert.True(db.SemesterRecords.Single(r => r.StudentId == student).NotRegistered);
            }
            Assert.Equal(ResultStatus.Forbidden, (await Enroll(student, u.AddSection(u.Prog1, u.FallId))).Status);

            await Registrar.CancelNonRegistrationWarningAsync(student, warning.Id, new BoardDecisionRequest { Reason = "Medical excuse" });
            using (var db = u.NewContext())
                Assert.Equal(0, db.Students.Find(student)!.WarningCount);
            Assert.Equal(ResultStatus.Created, (await Enroll(student, u.AddSection(u.Physics, u.FallId))).Status);
        }

        [Fact]
        public async Task UnderMinimumLoad_IsListed_UntilTheBoardMakesAnException()
        {
            var student = u.AddStudent("S1");
            await Enroll(student, u.AddSection(u.Math1, u.FallId));

            var under = Assert.Single((await Registrar.GetUnderMinimumLoadAsync(u.FallId)).Value!);
            Assert.Equal((3, 9), (under.RegisteredHours, under.MinimumHours));
            Assert.True((await Registration.GetSummaryAsync(student, u.FallId)).Value!.BelowMinimum);

            await Registrar.GrantMinimumLoadExceptionAsync(student, new MinimumLoadExceptionRequest { SemesterId = u.FallId, Reason = "Working" }, "registrar");
            Assert.Empty((await Registrar.GetUnderMinimumLoadAsync(u.FallId)).Value!);
        }
        #endregion

        #region Transfers (art. 3) and program changes
        [Fact]
        public async Task TransferredCourse_CountsAsPassed()
        {
            var student = u.AddStudent("S1");
            var result = await Registrar.AddTransferCreditAsync(student,
                new TransferCreditRequest { CourseId = u.Math1, Institution = "Other institute", OriginalCourse = "Math I", Mark = 85, Reason = "Clearing" }, "registrar");

            Assert.Equal(ResultStatus.Created, result.Status);
            Assert.Equal("B+", result.Value!.Letter);
            using (var db = u.NewContext())
                Assert.Equal(3, db.Students.Find(student)!.EarnedCreditHours);
            Assert.Equal(ResultStatus.Created, (await Enroll(student, u.AddSection(u.Math2, u.FallId))).Status);

            var transcript = (await u.Service<IAcademicRecordService>().GetTranscriptAsync(student)).Value!;
            Assert.Single(transcript.TransferCredits);
            var audit = (await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!;
            Assert.Equal("Transferred", audit.MandatoryCourses.Single(c => c.CourseCode == "MTH101").Status);
        }

        [Fact]
        public async Task Transfer_FailedMark_OrAfterSeventyFivePercent_IsRefused()
        {
            var student = u.AddStudent("S1");
            Assert.Equal(ResultStatus.Invalid, (await Registrar.AddTransferCreditAsync(student,
                new TransferCreditRequest { CourseId = u.Math1, Institution = "X", OriginalCourse = "Math I", Mark = 50, Reason = "Clearing" }, null)).Status);

            foreach (var course in new[] { u.Prog1, u.Physics, u.Art })
                u.AddCompleted(student, course, LetterGrade.B, 3.0m);
            await RecalculateAsync(student); // 9 of 12 hours = 75 %
            Assert.Equal(ResultStatus.Invalid, (await Registrar.AddTransferCreditAsync(student,
                new TransferCreditRequest { CourseId = u.Math1, Institution = "X", OriginalCourse = "Math I", Mark = 90, Reason = "Clearing" }, null)).Status);
        }

        [Fact]
        public async Task ProgramChange_AtMostTwice()
        {
            var student = u.AddStudent("S1");
            int other;
            using (var db = u.NewContext())
            {
                var program = new AcademicProgram { Code = "IS", Name = "Information Systems", DepartmentId = u.DepartmentId, RequiredCreditHours = 12 };
                db.Programs.Add(program);
                db.SaveChanges();
                other = program.Id;
            }
            var people = u.Service<IPeopleService>();
            StudentRequest Request(int programId) => new()
            {
                StudentNumber = "S1", FullName = "Student S1", Email = "s1@u.edu", ProgramId = programId, AdmissionYear = 2025
            };

            Assert.Equal(ResultStatus.Success, (await people.UpdateStudentAsync(student, Request(other))).Status);
            Assert.Equal(ResultStatus.Success, (await u.Service<IPeopleService>().UpdateStudentAsync(student, Request(u.ProgramId))).Status);
            var third = await u.Service<IPeopleService>().UpdateStudentAsync(student, Request(other));
            Assert.Equal(ResultStatus.Conflict, third.Status);
        }
        #endregion

        #region Sections (arts. 8 and 26) and admission (art. 2)
        [Fact]
        public async Task CancelledSection_DropsItsStudents()
        {
            var student = u.AddStudent("S1");
            var section = u.AddSection(u.Math1, u.FallId);
            await Enroll(student, section);

            var result = await Registrar.CancelSectionAsync(section, new CancelSectionRequest { Reason = "Only one student" });

            Assert.True(result.Value!.IsCancelled);
            using var db = u.NewContext();
            Assert.Equal(EnrollmentStatus.Dropped, db.Enrollments.Single(e => e.SectionId == section).Status);
            Assert.DoesNotContain((await Registration.GetAvailableSectionsAsync(student, u.FallId)).Value!, s => s.Section.Id == section);
        }

        [Fact]
        public async Task FinalExamClash_IsRejected()
        {
            var student = u.AddStudent("S1");
            var a = u.AddSection(u.Math1, u.FallId, day: DayOfWeek.Sunday);
            var b = u.AddSection(u.Prog1, u.FallId, day: DayOfWeek.Monday);
            using (var db = u.NewContext())
            {
                var exam = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
                db.Sections.Find(a)!.FinalExamAt = exam;
                db.Sections.Find(b)!.FinalExamAt = exam.AddHours(1);
                db.SaveChanges();
            }
            await Enroll(student, a);

            var result = await Enroll(student, b);
            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("Final exam clashes", result.Message);
        }

        [Fact]
        public async Task ScienceTrack_NeedsMath2_BeforeLevelTwo()
        {
            var student = u.AddStudent("S1");
            int level2;
            using (var db = u.NewContext())
            {
                var course = new Course { Code = "CSE201", Title = "Level two", CreditHours = 3, DepartmentId = u.DepartmentId };
                db.Courses.Add(course);
                db.Programs.Find(u.ProgramId)!.ScienceTrackMathCourseId = u.Math2;
                db.Students.Find(student)!.SecondaryTrack = SecondaryTrack.Science;
                db.SaveChanges();
                level2 = course.Id;
            }

            var result = await Enroll(student, u.AddSection(level2, u.FallId));
            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("science track", result.Message);

            u.AddCompleted(student, u.Math2, LetterGrade.C, 2.0m);
            Assert.Equal(ResultStatus.Created, (await Enroll(student, u.AddSection(level2, u.FallId, code: "02"))).Status);
        }

        [Fact]
        public async Task CourseNeedingHoursPassed_IsBlocked()
        {
            var student = u.AddStudent("S1");
            using (var db = u.NewContext())
            {
                db.Courses.Find(u.Art)!.MinimumEarnedHours = 66; // e.g. summer training (art. 21)
                db.SaveChanges();
            }
            var result = await Enroll(student, u.AddSection(u.Art, u.FallId));
            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("needs 66 credit hours passed", result.Message);
        }
        #endregion

        #region Pass/fail (art. 21), study period (art. 20), honours (art. 12)
        [Fact]
        public async Task PassFailCourse_IsOutsideTheGpaAndHours()
        {
            var student = u.AddStudent("S1");
            using (var db = u.NewContext())
            {
                db.Courses.Find(u.Art)!.IsPassFail = true;
                db.SaveChanges();
            }
            u.AddCompleted(student, u.Art, LetterGrade.P, 0m);
            u.AddCompleted(student, u.Math1, LetterGrade.A, 4.0m);
            await RecalculateAsync(student);

            using (var db = u.NewContext())
            {
                var s = db.Students.Find(student)!;
                Assert.Equal(4.0m, s.CumulativeGpa);
                Assert.Equal(3, s.EarnedCreditHours);
            }
            var audit = (await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!;
            Assert.Equal("Passed", audit.ElectiveCourses.Single(c => c.CourseCode == "ART101").Status);
        }

        [Fact]
        public async Task MoreThanTwentyRegularSemesters_Dismisses()
        {
            int student;
            using (var db = u.NewContext())
            {
                var s = new Student { StudentNumber = "OLD", FullName = "Old student", Email = "old@u.edu", ProgramId = u.ProgramId, AdmissionYear = 2015 };
                db.Students.Add(s);
                db.SaveChanges();
                student = s.Id;
            }
            for (var year = 2016; year <= 2025; year++)
            {
                u.AddSemester(Term.Spring, year);
                u.AddSemester(Term.Fall, year);
            }
            // Fall 2015 is missing, so: 20 added + Spring 2026 + Fall 2026 = 22 regular semesters since admission.
            await RecalculateAsync(student);

            using var check = u.NewContext();
            Assert.Equal(AcademicStanding.Dismissed, check.Students.Find(student)!.Standing);
            Assert.Equal(StudentStatus.Dismissed, check.Students.Find(student)!.Status);
        }

        [Fact]
        public async Task Honours_NotForAStudentWhoFailed()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.F, 0m);
            u.AddCompleted(student, u.Prog1, LetterGrade.A, 4.0m);
            await RecalculateAsync(student);

            var audit = (await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!;
            Assert.False(audit.HonoursEligible);
            Assert.Contains("Failed a course.", audit.HonoursNotes);
        }
        #endregion
    }
}
