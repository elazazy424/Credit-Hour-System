using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL.Entities;

namespace CHS.Tests
{
    public class GradingTests : IDisposable
    {
        private readonly TestUniversity u = new();
        public void Dispose() => u.Dispose();

        private IGradingService Grading => u.Service<IGradingService>();

        private async Task<(int Section, int Student, int Enrollment)> EnrolledAsync(int courseId = 0, string number = "S1")
        {
            var student = u.AddStudent(number);
            var section = u.AddSection(courseId == 0 ? u.Math1 : courseId, u.FallId);
            var enrolled = await u.Service<IRegistrationService>().EnrollAsync(student, new EnrollRequest { SectionId = section });
            return (section, student, enrolled.Value!.Enrollment.Id);
        }

        /// <summary>Marks for a theory course: midterm /20, continuous assessment /20, final /60.</summary>
        private static SaveGradesRequest Marks(int enrollmentId, decimal mid, decimal work, decimal final, decimal? practical = null) =>
            new() { Grades = { new GradeInput { EnrollmentId = enrollmentId, Midterm = mid, Coursework = work, PracticalExam = practical, Final = final } } };

        [Fact]
        public async Task FullWorkflow_PublishesGradeAndRecalculatesGpa()
        {
            var (section, student, enrollment) = await EnrolledAsync();

            var draft = await Grading.SaveDraftAsync(section, Marks(enrollment, 18, 18, 50)); // 86 → B+
            Assert.Equal(GradeStatus.Draft, draft.Value!.Status);
            Assert.Equal("B+", draft.Value.Entries.Single().Letter);

            Assert.Equal(GradeStatus.Submitted, (await Grading.SubmitAsync(section)).Value!.Status);
            Assert.Equal(ResultStatus.Conflict, (await Grading.SaveDraftAsync(section, Marks(enrollment, 20, 20, 60))).Status);
            Assert.Equal(ResultStatus.Conflict, (await Grading.PublishAsync(section)).Status);
            Assert.Equal(GradeStatus.Approved, (await Grading.ApproveAsync(section)).Value!.Status);
            Assert.Equal(GradeStatus.Published, (await Grading.PublishAsync(section)).Value!.Status);

            using var db = u.NewContext();
            var s = db.Students.Single(x => x.Id == student);
            Assert.Equal(3.3m, s.CumulativeGpa);
            Assert.Equal(3, s.EarnedCreditHours);
            Assert.Equal(EnrollmentStatus.Completed, db.Enrollments.Single(e => e.Id == enrollment).Status);
            Assert.Single(db.SemesterRecords.Where(r => r.StudentId == student && r.SemesterId == u.FallId));
            Assert.Contains(db.OutboxMessages, m => m.Type == OutboxTypes.GradesPublished);
        }

        [Fact]
        public async Task Submit_WithMissingGrades_IsInvalid()
        {
            var (section, _, enrollment) = await EnrolledAsync();
            await EnrolledSecondStudentAsync(section);
            await Grading.SaveDraftAsync(section, Marks(enrollment, 10, 10, 40));

            Assert.Equal(ResultStatus.Invalid, (await Grading.SubmitAsync(section)).Status);
        }

        private async Task EnrolledSecondStudentAsync(int section)
        {
            var other = u.AddStudent("S2");
            await u.Service<IRegistrationService>().EnrollAsync(other, new EnrollRequest { SectionId = section });
        }

        [Fact]
        public async Task Return_GoesBackToDraft()
        {
            var (section, _, enrollment) = await EnrolledAsync();
            await Grading.SaveDraftAsync(section, Marks(enrollment, 10, 10, 40));
            await Grading.SubmitAsync(section);

            var returned = await Grading.ReturnAsync(section, new ReturnGradesRequest { Comment = "Check the midterm marks" });

            Assert.Equal(GradeStatus.Draft, returned.Value!.Status);
            Assert.True((await Grading.SaveDraftAsync(section, Marks(enrollment, 12, 10, 40))).Succeeded);
        }

        [Fact]
        public async Task Correction_IsAuditedWithReason()
        {
            var (section, student, enrollment) = await EnrolledAsync();
            await Grading.SaveDraftAsync(section, Marks(enrollment, 10, 10, 35)); // 55 → F (the lowest pass is 60)
            await Grading.SubmitAsync(section);
            await Grading.ApproveAsync(section);
            await Grading.PublishAsync(section);

            var corrected = await Grading.CorrectAsync(enrollment, new GradeCorrectionRequest
            {
                Midterm = 18, Coursework = 18, Final = 58, Reason = "Final exam re-marked after appeal"
            });

            Assert.Equal("A", corrected.Value!.Letter); // 94
            using var db = u.NewContext();
            Assert.Equal(4.0m, db.Students.Single(s => s.Id == student).CumulativeGpa);
            Assert.Contains(db.AuditEntries, a => a.EntityName == nameof(Enrollment) && a.Reason == "Final exam re-marked after appeal");
        }

        [Fact]
        public async Task Absences_BarFromFinal_AndForceF()
        {
            var (section, _, enrollment) = await EnrolledAsync();
            for (var week = 1; week <= 4; week++)
                await Grading.RecordAbsencesAsync(section, new RecordAbsencesRequest { Week = week, AbsentEnrollmentIds = { enrollment } });

            var attendance = (await Grading.GetAttendanceAsync(section)).Value!.Single();
            Assert.True(attendance.ExamBarred);
            Assert.Equal(4, attendance.AbsentWeeks.Count);

            var sheet = await Grading.SaveDraftAsync(section, Marks(enrollment, 20, 20, 60));
            Assert.Equal("F", sheet.Value!.Entries.Single().Letter);

            // Marking week 4 as present lifts the bar.
            await Grading.RecordAbsencesAsync(section, new RecordAbsencesRequest { Week = 4 });
            Assert.False((await Grading.GetAttendanceAsync(section)).Value!.Single().ExamBarred);
        }

        [Fact]
        public async Task TheoryCourse_LimitsAndNoPracticalExam()
        {
            var (section, _, enrollment) = await EnrolledAsync();

            var sheet = (await Grading.GetGradeSheetAsync(section)).Value!;
            Assert.False(sheet.HasPracticalExam);
            Assert.Equal(20m, sheet.Limits.Coursework);
            Assert.Null(sheet.Limits.PracticalExam);

            Assert.Equal(ResultStatus.Invalid, (await Grading.SaveDraftAsync(section, Marks(enrollment, 10, 10, 40, practical: 5))).Status);
        }

        [Fact]
        public async Task PracticalCourse_SplitsCourseworkWithThePracticalExam()
        {
            using (var db = u.NewContext())
            {
                db.Courses.Find(u.Physics)!.HasPracticalExam = true;
                db.SaveChanges();
            }
            var (section, _, enrollment) = await EnrolledAsync(u.Physics);

            Assert.Equal(10m, (await Grading.GetGradeSheetAsync(section)).Value!.Limits.Coursework);
            Assert.Equal(ResultStatus.Invalid, (await Grading.SaveDraftAsync(section, Marks(enrollment, 20, 15, 50, practical: 10))).Status);

            var missingPractical = await Grading.SaveDraftAsync(section, Marks(enrollment, 20, 10, 50));
            Assert.Null(missingPractical.Value!.Entries.Single().Letter);

            var full = await Grading.SaveDraftAsync(section, Marks(enrollment, 16, 8, 50, practical: 8)); // 82 → B
            Assert.Equal(82m, full.Value!.Entries.Single().Total);
            Assert.Equal("B", full.Value.Entries.Single().Letter);
        }

        [Fact]
        public async Task RetakeOfFailedCourse_IsCappedAtBPlus()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.F, 0m);
            var section = u.AddSection(u.Math1, u.FallId);
            var enrolled = await u.Service<IRegistrationService>().EnrollAsync(student, new EnrollRequest { SectionId = section });
            var enrollment = enrolled.Value!.Enrollment.Id;

            var sheet = await Grading.SaveDraftAsync(section, Marks(enrollment, 20, 20, 58)); // 98 → A+, capped
            var entry = sheet.Value!.Entries.Single();
            Assert.Equal("B+", entry.GradeCap);
            Assert.Equal("B+", entry.Letter);
            Assert.Equal(3.3m, entry.GradePoints);
        }

        [Fact]
        public async Task ExcusedAbsence_GivesIncomplete()
        {
            var (section, _, enrollment) = await EnrolledAsync();
            for (var week = 1; week <= 4; week++)
                await Grading.RecordAbsencesAsync(section, new RecordAbsencesRequest { Week = week, AbsentEnrollmentIds = { enrollment } });

            var entry = await u.Service<IAcademicActionsService>().ExcuseAbsenceAsync(enrollment, new BoardDecisionRequest { Reason = "Hospital stay" });

            Assert.Equal("I", entry.Value!.Letter);
            Assert.True(entry.Value.AbsenceExcused);
            Assert.Equal("I", (await Grading.SaveDraftAsync(section, Marks(enrollment, 20, 20, 0))).Value!.Entries.Single().Letter);
        }
    }

    public class AcademicRecordTests : IDisposable
    {
        private readonly TestUniversity u = new();
        public void Dispose() => u.Dispose();

        [Fact]
        public async Task Retake_BestAttemptCountsInGpa()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.F, 0m, u.SpringId);
            u.AddCompleted(student, u.Math1, LetterGrade.B, 3.0m, u.FallId);

            await RecalculateAsync(student);

            var transcript = (await u.Service<IAcademicRecordService>().GetTranscriptAsync(student)).Value!;
            Assert.Equal(3.0m, transcript.CumulativeGpa);
            Assert.Equal(3, transcript.EarnedCreditHours);
            Assert.Equal(2, transcript.Semesters.Count);
            Assert.False(transcript.Semesters[0].Courses.Single().CountsInGpa);
        }

        [Fact]
        public async Task LowGpa_NoWarningInFirstSemester_ThenWarned()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.D, 1.0m, u.SpringId);
            await RecalculateAsync(student);
            using (var db = u.NewContext())
                Assert.Equal(AcademicStanding.Good, db.Students.Single(s => s.Id == student).Standing);

            u.AddCompleted(student, u.Prog1, LetterGrade.DPlus, 1.3m, u.FallId);
            await RecalculateAsync(student);

            using var after = u.NewContext();
            var s = after.Students.Single(x => x.Id == student);
            Assert.Equal(AcademicStanding.Probation, s.Standing);
            Assert.Equal(1, s.WarningCount);
            Assert.True(after.SemesterRecords.Single(r => r.StudentId == student && r.SemesterId == u.FallId).Warned);
        }

        [Fact]
        public async Task FourWarningsAtLevelOne_Dismiss_ThenFinalChance()
        {
            var student = u.AddStudent("S1");
            int NewSemester(int year, Term term)
            {
                using var db = u.NewContext();
                var month = term == Term.Fall ? 9 : 2;
                var semester = new Semester
                {
                    Name = $"{term} {year}", Term = term, Year = year, StartDate = new(year, month, 1), EndDate = new(year, month + 3, 28),
                    RegistrationStart = new(year, month, 1), RegistrationEnd = new(year, month, 10),
                    AddDropDeadline = new(year, month, 14), WithdrawDeadline = new(year, month + 2, 1)
                };
                db.Semesters.Add(semester);
                db.SaveChanges();
                return semester.Id;
            }

            // Five regular semesters with a D: no warning in the first, then four warnings in a row at level 1.
            var courses = new[] { u.Math1, u.Math2, u.Prog1, u.Prog2, u.Physics };
            for (var i = 0; i < courses.Length; i++)
                u.AddCompleted(student, courses[i], LetterGrade.D, 1.0m, NewSemester(2015 + i / 2, i % 2 == 0 ? Term.Fall : Term.Spring));
            await RecalculateAsync(student);

            using (var db = u.NewContext())
            {
                var s = db.Students.Single(x => x.Id == student);
                Assert.Equal(AcademicStanding.Dismissed, s.Standing);
                Assert.Equal(StudentStatus.Dismissed, s.Status);
                Assert.Equal(4, s.WarningCount);
                Assert.Equal(15, s.EarnedCreditHours); // 15 of 12 required: well over 80 %
            }

            var chance = await u.Service<IAcademicActionsService>().GrantFinalChanceAsync(student,
                new FinalChanceRequest { SemesterId = NewSemester(2025, Term.Spring), Reason = "Board meeting 7" });

            Assert.Equal(AcademicStanding.FinalWarning, chance.Value!.Standing);
            Assert.Equal(StudentStatus.Active, chance.Value.Status);
        }

        [Fact]
        public async Task SummerSemester_GivesNoWarning()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.D, 1.0m, u.SpringId);
            u.AddCompleted(student, u.Prog1, LetterGrade.D, 1.0m, u.SummerId);
            await RecalculateAsync(student);

            using var db = u.NewContext();
            Assert.Equal(0, db.Students.Single(s => s.Id == student).WarningCount);
        }

        [Fact]
        public async Task WaivedPrerequisite_HoldsThePass()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Prog1, LetterGrade.F, 0m, u.SpringId);
            var waiver = await u.Service<IAcademicActionsService>().GrantWaiverAsync(student,
                new PrerequisiteWaiverRequest { CourseId = u.Prog2, RequiredCourseId = u.Prog1, Reason = "Board decision 12" }, "registrar");
            Assert.Equal(ResultStatus.Created, waiver.Status);

            u.AddCompleted(student, u.Prog2, LetterGrade.B, 3.0m, u.FallId);
            await RecalculateAsync(student);
            using (var db = u.NewContext())
                Assert.Equal(0, db.Students.Single(s => s.Id == student).EarnedCreditHours);

            u.AddCompleted(student, u.Prog1, LetterGrade.C, 2.0m, u.FallId);
            await RecalculateAsync(student);
            using var after = u.NewContext();
            Assert.Equal(6, after.Students.Single(s => s.Id == student).EarnedCreditHours);
        }

        [Fact]
        public async Task DegreeAudit_ListsOutstandingRequirements()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.A, 4.0m);
            u.AddCompleted(student, u.Prog1, LetterGrade.A, 4.0m);
            await RecalculateAsync(student);

            var audit = (await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!;

            Assert.False(audit.EligibleToGraduate);
            Assert.Contains(audit.OutstandingRequirements, r => r.Contains("PHY101"));
            Assert.Contains(audit.OutstandingRequirements, r => r.Contains("Elective"));
            Assert.Equal("Passed", audit.MandatoryCourses.Single(c => c.CourseCode == "MTH101").Status);
        }

        [Fact]
        public async Task DegreeAudit_AllDone_IsEligible()
        {
            var student = u.AddStudent("S1");
            // Bylaw art. 20: at least 7 regular semesters of study.
            var semesters = new[]
            {
                u.AddSemester(Term.Fall, 2023), u.AddSemester(Term.Spring, 2024), u.AddSemester(Term.Fall, 2024),
                u.AddSemester(Term.Spring, 2025), u.AddSemester(Term.Fall, 2025), u.SpringId, u.FallId
            };
            var courses = new[] { u.Math1, u.Prog1, u.Physics, u.Art, u.Math2, u.Prog2, u.Prog2Lab };
            for (var i = 0; i < courses.Length; i++)
                u.AddCompleted(student, courses[i], LetterGrade.B, 3.0m, semesters[i]);
            await RecalculateAsync(student);

            var audit = (await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!;
            Assert.True(audit.EligibleToGraduate, string.Join(" ", audit.OutstandingRequirements));
            Assert.Equal(7, audit.RegularSemestersStudied);
            Assert.Equal("VeryGood", audit.Rating);
        }

        [Fact]
        public async Task DegreeAudit_FewerThanSevenSemesters_IsNotEligible()
        {
            var student = u.AddStudent("S1");
            foreach (var course in new[] { u.Math1, u.Prog1, u.Physics, u.Art })
                u.AddCompleted(student, course, LetterGrade.B, 3.0m);
            await RecalculateAsync(student);

            var audit = (await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!;
            Assert.False(audit.EligibleToGraduate);
            Assert.Contains(audit.OutstandingRequirements, r => r.Contains("Regular semesters of study: 1 of at least 7"));
        }

        private async Task RecalculateAsync(int studentId)
        {
            var scope = u.Service<IServiceProvider>();
            var records = (IAcademicRecordService)scope.GetService(typeof(IAcademicRecordService))!;
            var db = (CHS.DAL.AppDbContext)scope.GetService(typeof(CHS.DAL.AppDbContext))!;
            await records.RecalculateAsync(studentId);
            await db.SaveChangesAsync();
        }
    }
}
