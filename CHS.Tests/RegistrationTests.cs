using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace CHS.Tests
{
    public class RegistrationTests : IDisposable
    {
        private readonly TestUniversity u = new();
        public void Dispose() => u.Dispose();

        private IRegistrationService Registration => u.Service<IRegistrationService>();

        private Task<Result<EnrollOutcomeDto>> Enroll(int studentId, int sectionId, bool retake = false) =>
            Registration.EnrollAsync(studentId, new EnrollRequest { SectionId = sectionId, IsRetake = retake });

        [Fact]
        public async Task Enroll_TakesASeat()
        {
            var student = u.AddStudent("S1");
            var section = u.AddSection(u.Math1, u.FallId);

            var result = await Enroll(student, section);

            Assert.Equal(ResultStatus.Created, result.Status);
            Assert.Equal(EnrollmentStatus.Registered, result.Value!.Enrollment.Status);
            using var db = u.NewContext();
            Assert.Equal(1, db.Sections.Single(s => s.Id == section).EnrolledCount);
            Assert.Single(db.OutboxMessages.Where(m => m.Type == OutboxTypes.EnrollmentChanged));
        }

        [Fact]
        public async Task Enroll_MissingPrerequisite_IsRejected()
        {
            var student = u.AddStudent("S1");
            var result = await Enroll(student, u.AddSection(u.Math2, u.FallId));

            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("MTH101", result.Message);
        }

        [Fact]
        public async Task Enroll_PassedPrerequisite_IsAccepted()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.C, 2.4m);

            Assert.True((await Enroll(student, u.AddSection(u.Math2, u.FallId))).Succeeded);
        }

        [Fact]
        public async Task Enroll_FailedPrerequisite_IsRejected()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.F, 0m);

            Assert.Equal(ResultStatus.Invalid, (await Enroll(student, u.AddSection(u.Math2, u.FallId))).Status);
        }

        [Fact]
        public async Task Corequisite_CanBeTakenTheSameSemester()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Prog1, LetterGrade.B, 3m);
            var lab = u.AddSection(u.Prog2Lab, u.FallId, day: DayOfWeek.Monday);

            Assert.Equal(ResultStatus.Invalid, (await Enroll(student, lab)).Status);
            Assert.True((await Enroll(student, u.AddSection(u.Prog2, u.FallId, day: DayOfWeek.Tuesday))).Succeeded);
            Assert.True((await Enroll(student, lab)).Succeeded);
        }

        [Fact]
        public async Task TimetableClash_IsRejected()
        {
            var student = u.AddStudent("S1");
            Assert.True((await Enroll(student, u.AddSection(u.Math1, u.FallId, hour: 8))).Succeeded);

            var result = await Enroll(student, u.AddSection(u.Physics, u.FallId, hour: 9, instructorId: u.OtherInstructorId));

            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("clash", result.Message);
        }

        [Fact]
        public async Task SameCourseTwice_IsConflict()
        {
            var student = u.AddStudent("S1");
            Assert.True((await Enroll(student, u.AddSection(u.Math1, u.FallId, code: "01"))).Succeeded);

            var result = await Enroll(student, u.AddSection(u.Math1, u.FallId, code: "02", day: DayOfWeek.Monday, instructorId: u.OtherInstructorId));
            Assert.Equal(ResultStatus.Conflict, result.Status);
        }

        [Fact]
        public async Task PassedCourse_NeedsRetakeFlag()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.D, 1.5m);
            var section = u.AddSection(u.Math1, u.FallId);

            Assert.Equal(ResultStatus.Invalid, (await Enroll(student, section)).Status);
            var retake = await Enroll(student, section, retake: true);
            Assert.True(retake.Succeeded);
            Assert.True(retake.Value!.Enrollment.IsRetake);
        }

        [Fact]
        public async Task HourLimit_IsEnforced()
        {
            // Summer with no GPA ≥ 3 allows 6 hours.
            var student = u.AddStudent("S1");
            Assert.True((await Enroll(student, u.AddSection(u.Math1, u.SummerId, hour: 8))).Succeeded);
            Assert.True((await Enroll(student, u.AddSection(u.Prog1, u.SummerId, hour: 10))).Succeeded);

            var result = await Enroll(student, u.AddSection(u.Physics, u.SummerId, hour: 12));
            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("maximum", result.Message);
        }

        [Fact]
        public async Task RegistrationHold_Forbids()
        {
            var student = u.AddStudent("S1");
            await u.Service<IPeopleService>().PlaceHoldAsync(student, new HoldRequest { Type = HoldType.Financial, Reason = "Unpaid fees" }, "bursar");

            var result = await Enroll(student, u.AddSection(u.Math1, u.FallId));
            Assert.Equal(ResultStatus.Forbidden, result.Status);
            Assert.Contains("Unpaid fees", result.Message);
        }

        [Fact]
        public async Task OutsideRegistrationWindow_Forbids()
        {
            var student = u.AddStudent("S1");
            var section = u.AddSection(u.Math1, u.FallId);
            u.Clock.Now = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

            Assert.Equal(ResultStatus.Forbidden, (await Enroll(student, section)).Status);
        }

        [Fact]
        public async Task FullSection_Waitlist_GetsTheFreedSeat()
        {
            var first = u.AddStudent("S1");
            var second = u.AddStudent("S2");
            var section = u.AddSection(u.Math1, u.FallId, capacity: 1);

            var taken = await Enroll(first, section);
            Assert.True(taken.Succeeded);
            Assert.Equal(ResultStatus.Conflict, (await Enroll(second, section)).Status);

            var waiting = await Registration.JoinWaitlistAsync(second, section);
            Assert.Equal(ResultStatus.Created, waiting.Status);
            Assert.Equal(1, waiting.Value!.Position);

            Assert.True((await Registration.DropAsync(first, taken.Value!.Enrollment.Id)).Succeeded);

            using var db = u.NewContext();
            Assert.Equal(EnrollmentStatus.Registered, db.Enrollments.Single(e => e.StudentId == second).Status);
            Assert.Equal(WaitlistStatus.Enrolled, db.WaitlistEntries.Single().Status);
            Assert.Equal(1, db.Sections.Single(s => s.Id == section).EnrolledCount);
        }

        [Fact]
        public async Task Waitlist_IsRefusedWhenSeatsAreFree()
        {
            var student = u.AddStudent("S1");
            Assert.Equal(ResultStatus.Conflict, (await Registration.JoinWaitlistAsync(student, u.AddSection(u.Math1, u.FallId))).Status);
        }

        [Fact]
        public async Task DropAfterAddDropDeadline_IsWithdrawalWithW()
        {
            var student = u.AddStudent("S1");
            var enrolled = await Enroll(student, u.AddSection(u.Math1, u.FallId));
            u.Clock.Now = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

            var result = await Registration.DropAsync(student, enrolled.Value!.Enrollment.Id);

            Assert.Equal(EnrollmentStatus.Withdrawn, result.Value!.Status);
            Assert.Equal("W", result.Value.LetterGrade);
        }

        [Fact]
        public async Task DropAfterWithdrawDeadline_IsRefused()
        {
            var student = u.AddStudent("S1");
            var enrolled = await Enroll(student, u.AddSection(u.Math1, u.FallId));
            u.Clock.Now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

            Assert.Equal(ResultStatus.Invalid, (await Registration.DropAsync(student, enrolled.Value!.Enrollment.Id)).Status);
        }

        [Fact]
        public async Task AdvisorApproval_PendingThenRejected_FreesTheSeat()
        {
            u.Academic.RequireAdvisorApproval = true;
            var student = u.AddStudent("S1", u.AdvisorId);
            var section = u.AddSection(u.Math1, u.FallId);

            var enrolled = await Enroll(student, section);
            Assert.Equal(EnrollmentStatus.PendingApproval, enrolled.Value!.Enrollment.Status);

            var pending = await Registration.GetPendingApprovalsAsync(u.AdvisorId, new PageRequest());
            Assert.Equal(1, pending.TotalCount);

            var decided = await Registration.DecideAsync(enrolled.Value.Enrollment.Id, new AdvisorDecisionRequest { Approve = false, Comment = "Take MTH later" });
            Assert.Equal(EnrollmentStatus.Rejected, decided.Value!.Status);

            using var db = u.NewContext();
            Assert.Equal(0, db.Sections.Single(s => s.Id == section).EnrolledCount);
        }

        [Fact]
        public async Task AvailableSections_ExplainWhy()
        {
            var student = u.AddStudent("S1");
            u.AddSection(u.Math1, u.FallId);
            u.AddSection(u.Math2, u.FallId, day: DayOfWeek.Monday);

            var available = (await Registration.GetAvailableSectionsAsync(student, u.FallId)).Value!;

            Assert.True(available.Single(a => a.Section.CourseCode == "MTH101").CanEnroll);
            var blocked = available.Single(a => a.Section.CourseCode == "MTH102");
            Assert.False(blocked.CanEnroll);
            Assert.Contains(blocked.Reasons, r => r.Contains("Prerequisite"));
        }

        [Fact]
        public async Task SeatsAreNeverOversold()
        {
            var section = u.AddSection(u.Math1, u.FallId, capacity: 3);
            var students = Enumerable.Range(1, 8).Select(i => u.AddStudent("S" + i)).ToList();

            foreach (var s in students)
                await Enroll(s, section);

            using var db = u.NewContext();
            Assert.Equal(3, db.Sections.Single(s => s.Id == section).EnrolledCount);
            Assert.Equal(3, await db.Enrollments.CountAsync(e => e.SectionId == section && e.Status == EnrollmentStatus.Registered));
        }
    }
}
