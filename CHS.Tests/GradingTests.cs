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

        private static SaveGradesRequest Marks(int enrollmentId, decimal mid, decimal work, decimal pre, decimal final) =>
            new() { Grades = { new GradeInput { EnrollmentId = enrollmentId, Midterm = mid, Coursework = work, PreFinal = pre, Final = final } } };

        [Fact]
        public async Task FullWorkflow_PublishesGradeAndRecalculatesGpa()
        {
            var (section, student, enrollment) = await EnrolledAsync();

            var draft = await Grading.SaveDraftAsync(section, Marks(enrollment, 9, 18, 9, 50)); // 86 → B+
            Assert.Equal(GradeStatus.Draft, draft.Value!.Status);
            Assert.Equal("B+", draft.Value.Entries.Single().Letter);

            Assert.Equal(GradeStatus.Submitted, (await Grading.SubmitAsync(section)).Value!.Status);
            Assert.Equal(ResultStatus.Conflict, (await Grading.SaveDraftAsync(section, Marks(enrollment, 10, 20, 10, 60))).Status);
            Assert.Equal(ResultStatus.Conflict, (await Grading.PublishAsync(section)).Status);
            Assert.Equal(GradeStatus.Approved, (await Grading.ApproveAsync(section)).Value!.Status);
            Assert.Equal(GradeStatus.Published, (await Grading.PublishAsync(section)).Value!.Status);

            using var db = u.NewContext();
            var s = db.Students.Single(x => x.Id == student);
            Assert.Equal(3.2m, s.CumulativeGpa);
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
            await Grading.SaveDraftAsync(section, Marks(enrollment, 5, 10, 5, 40));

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
            await Grading.SaveDraftAsync(section, Marks(enrollment, 5, 10, 5, 40));
            await Grading.SubmitAsync(section);

            var returned = await Grading.ReturnAsync(section, new ReturnGradesRequest { Comment = "Check the midterm marks" });

            Assert.Equal(GradeStatus.Draft, returned.Value!.Status);
            Assert.True((await Grading.SaveDraftAsync(section, Marks(enrollment, 6, 10, 5, 40))).Succeeded);
        }

        [Fact]
        public async Task Correction_IsAuditedWithReason()
        {
            var (section, student, enrollment) = await EnrolledAsync();
            await Grading.SaveDraftAsync(section, Marks(enrollment, 5, 10, 5, 35)); // 55 → D
            await Grading.SubmitAsync(section);
            await Grading.ApproveAsync(section);
            await Grading.PublishAsync(section);

            var corrected = await Grading.CorrectAsync(enrollment, new GradeCorrectionRequest
            {
                Midterm = 9, Coursework = 18, PreFinal = 9, Final = 58, Reason = "Final exam re-marked after appeal"
            });

            Assert.Equal("A", corrected.Value!.Letter);
            using var db = u.NewContext();
            Assert.Equal(3.7m, db.Students.Single(s => s.Id == student).CumulativeGpa);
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

            var sheet = await Grading.SaveDraftAsync(section, Marks(enrollment, 10, 20, 10, 60));
            Assert.Equal("F", sheet.Value!.Entries.Single().Letter);

            // Marking week 4 as present lifts the bar.
            await Grading.RecordAbsencesAsync(section, new RecordAbsencesRequest { Week = 4 });
            Assert.False((await Grading.GetAttendanceAsync(section)).Value!.Single().ExamBarred);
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
        public async Task LowGpa_PutsStudentOnProbation()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.D, 1.5m, u.SpringId);
            u.AddCompleted(student, u.Prog1, LetterGrade.DMinus, 1.0m, u.SpringId);

            await RecalculateAsync(student);

            using var db = u.NewContext();
            Assert.Equal(AcademicStanding.Probation, db.Students.Single(s => s.Id == student).Standing);
        }

        [Fact]
        public async Task DegreeAudit_ListsOutstandingRequirements()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.A, 3.7m);
            u.AddCompleted(student, u.Prog1, LetterGrade.A, 3.7m);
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
            foreach (var course in new[] { u.Math1, u.Prog1, u.Physics, u.Art })
                u.AddCompleted(student, course, LetterGrade.B, 3.0m);
            await RecalculateAsync(student);

            Assert.True((await u.Service<IAcademicRecordService>().GetDegreeAuditAsync(student)).Value!.EligibleToGraduate);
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
