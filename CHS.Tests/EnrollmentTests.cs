using CHS.BLL.Common;
using CHS.BLL.InstructorDtos;
using CHS.BLL.Repositories;
using CHS.BLL.StudentDtos;
using CHS.DAL.Entites;
using Microsoft.EntityFrameworkCore;
using static CHS.Tests.TestDatabase;

namespace CHS.Tests
{
    public class EnrollmentTests : IDisposable
    {
        private readonly TestDatabase db = new();

        public void Dispose() => db.Dispose();

        private async Task<OperationResult> Enroll(string code, string group, string semester = Fall, int studentId = 1)
        {
            using var context = db.NewContext();
            return await new StudentRepository(context).EnrollStudentInCourseGroup(new EnrollmentRequestDto
            {
                StudentId = studentId,
                CourseCode = code,
                SemesterTitle = semester,
                Group = group
            });
        }

        [Fact]
        public async Task Enroll_TakesSeat_AndCreatesUngradedEvaluation()
        {
            db.AddCourse("CS101", 3);
            var groupId = db.AddGroup("CS101", Fall, "A");

            var result = await Enroll("CS101", "A");

            Assert.Equal(OperationStatus.Success, result.Status);
            using var context = db.NewContext();
            Assert.Equal(1, (await context.CourseGroups.FindAsync(groupId))!.CurrentCapacity);
            var evaluation = await context.Evaluates.SingleAsync();
            Assert.Equal("U", evaluation.LetterGrade);
            Assert.Equal(3, (await context.studentTrackers.SingleAsync(t => t.SemesterTitle == Fall)).RecordedHours);
        }

        [Fact]
        public async Task Enroll_FullGroup_IsConflict_AndCapacityUnchanged()
        {
            db.AddCourse("CS101", 3);
            var groupId = db.AddGroup("CS101", Fall, "A", capacity: 0);

            var result = await Enroll("CS101", "A");

            Assert.Equal(OperationStatus.Conflict, result.Status);
            using var context = db.NewContext();
            Assert.Equal(0, (await context.CourseGroups.FindAsync(groupId))!.CurrentCapacity);
            Assert.Empty(context.Enrolls);
        }

        [Fact]
        public async Task Enroll_Twice_IsConflict()
        {
            db.AddCourse("CS101", 3);
            db.AddGroup("CS101", Fall, "A");
            db.AddGroup("CS101", Fall, "B", day: "Monday");

            await Enroll("CS101", "A");
            var second = await Enroll("CS101", "B");

            Assert.Equal(OperationStatus.Conflict, second.Status);
        }

        [Fact]
        public async Task Enroll_WithoutPassedPrerequisite_IsRejected()
        {
            db.AddCourse("CS101", 3);
            db.AddCourse("CS201", 3, prerequisite: "CS101");
            db.AddGroup("CS201", Fall, "A");

            var result = await Enroll("CS201", "A");

            Assert.Equal(OperationStatus.Invalid, result.Status);
            Assert.Contains("CS101", result.Message);
        }

        [Fact]
        public async Task Enroll_WithPassedPrerequisite_Succeeds()
        {
            db.AddCourse("CS101", 3);
            db.AddCourse("CS201", 3, prerequisite: "CS101");
            var springGroup = db.AddGroup("CS101", Spring, "A");
            db.AddResult(1, springGroup, "B", 3.0m);
            db.AddGroup("CS201", Fall, "A");

            var result = await Enroll("CS201", "A");

            Assert.Equal(OperationStatus.Success, result.Status);
        }

        [Fact]
        public async Task Enroll_FailedPrerequisite_DoesNotCount()
        {
            db.AddCourse("CS101", 3);
            db.AddCourse("CS201", 3, prerequisite: "CS101");
            var springGroup = db.AddGroup("CS101", Spring, "A");
            db.AddResult(1, springGroup, "F", 0m);
            db.AddGroup("CS201", Fall, "A");

            var result = await Enroll("CS201", "A");

            Assert.Equal(OperationStatus.Invalid, result.Status);
        }

        [Fact]
        public async Task Enroll_AlreadyPassedCourse_IsRejected_ButReEnrollIsAllowed()
        {
            db.AddCourse("CS101", 3);
            var springGroup = db.AddGroup("CS101", Spring, "A");
            db.AddResult(1, springGroup, "D", 1.5m);
            db.AddGroup("CS101", Fall, "A");

            var enroll = await Enroll("CS101", "A");
            Assert.Equal(OperationStatus.Conflict, enroll.Status);

            using var context = db.NewContext();
            var reEnroll = await new StudentRepository(context).ReEnrollInCourse(new EnrollmentRequestDto
            {
                StudentId = 1, CourseCode = "CS101", SemesterTitle = Fall, Group = "A"
            });
            Assert.Equal(OperationStatus.Success, reEnroll.Status);
        }

        [Fact]
        public async Task Enroll_OverMaximumHours_IsRejected()
        {
            // A student with a previous semester and GPA below 1 may take 12 hours.
            using (var context = db.NewContext())
            {
                context.studentTrackers.Add(new StudentTracker { StudentId = 1, SemesterTitle = Spring, Tracker = 1, MaximumHours = 21 });
                (await context.Students.FindAsync(1))!.AccumulativeGpa = 0.5m;
                await context.SaveChangesAsync();
            }
            db.AddCourse("CS101", 9);
            db.AddCourse("CS102", 4);
            db.AddGroup("CS101", Fall, "A", day: "Sunday");
            db.AddGroup("CS102", Fall, "A", day: "Monday");

            Assert.Equal(OperationStatus.Success, (await Enroll("CS101", "A")).Status);
            var second = await Enroll("CS102", "A");

            Assert.Equal(OperationStatus.Invalid, second.Status);
            Assert.Contains("12", second.Message);
        }

        [Fact]
        public async Task Enroll_TimetableClash_IsConflict()
        {
            db.AddCourse("CS101", 3);
            db.AddCourse("MA101", 3);
            db.AddGroup("CS101", Fall, "A", day: "Sunday", intervalId: 1);
            db.AddGroup("MA101", Fall, "A", day: "Sunday", intervalId: 1);

            await Enroll("CS101", "A");
            var result = await Enroll("MA101", "A");

            Assert.Equal(OperationStatus.Conflict, result.Status);
            Assert.Contains("clash", result.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Enroll_DifferentTime_SameDay_Succeeds()
        {
            db.AddCourse("CS101", 3);
            db.AddCourse("MA101", 3);
            db.AddGroup("CS101", Fall, "A", day: "Sunday", intervalId: 1);
            db.AddGroup("MA101", Fall, "A", day: "Sunday", intervalId: 2);

            await Enroll("CS101", "A");
            var result = await Enroll("MA101", "A");

            Assert.Equal(OperationStatus.Success, result.Status);
        }

        [Fact]
        public async Task Enroll_RegistrationClosed_IsRejected()
        {
            using (var context = db.NewContext())
            {
                context.Semesters.Add(new Semester { SemesterTitle = "Fall 2000", EndDate = "2000-12-31" });
                context.TimeTables.Add(new TimeTable { Id = 3, Year = 2000, SemesterTitle = "Fall 2000" });
                await context.SaveChangesAsync();
            }
            db.AddCourse("CS101", 3);
            using (var context = db.NewContext())
            {
                context.CourseGroups.Add(new CourseGroup { Id = 99, CourseCode = "CS101", SemesterTitle = "Fall 2000", Group = "A", Capacity = 10 });
                await context.SaveChangesAsync();
            }

            var result = await Enroll("CS101", "A", semester: "Fall 2000");

            Assert.Equal(OperationStatus.Invalid, result.Status);
        }

        [Fact]
        public async Task Withdraw_UsesTheGroupTheStudentIsIn()
        {
            db.AddCourse("CS101", 3);
            var groupA = db.AddGroup("CS101", Fall, "A", day: "Sunday");
            var groupB = db.AddGroup("CS101", Fall, "B", day: "Monday");
            await Enroll("CS101", "B");

            using (var context = db.NewContext())
            {
                var result = await new StudentRepository(context).WithdrawCourse(1, "CS101", Fall);
                Assert.Equal(OperationStatus.Success, result.Status);
            }

            using var check = db.NewContext();
            Assert.Empty(check.Enrolls);
            Assert.Equal("W", (await check.Evaluates.SingleAsync()).LetterGrade);
            Assert.Equal(0, (await check.CourseGroups.FindAsync(groupB))!.CurrentCapacity);
            Assert.Equal(0, (await check.CourseGroups.FindAsync(groupA))!.CurrentCapacity);
        }

        [Fact]
        public async Task Withdraw_NotEnrolled_IsNotFound()
        {
            db.AddCourse("CS101", 3);
            db.AddGroup("CS101", Fall, "A");

            using var context = db.NewContext();
            var result = await new StudentRepository(context).WithdrawCourse(1, "CS101", Fall);

            Assert.Equal(OperationStatus.NotFound, result.Status);
        }

        [Fact]
        public async Task PostGrades_FinalBelow30_IsFWithZeroPoints()
        {
            db.AddCourse("CS101", 3);
            db.AddGroup("CS101", Fall, "A");
            await Enroll("CS101", "A");

            using (var context = db.NewContext())
            {
                var result = await new InstructorRepository(context).PostGrades(
                    new[] { new EvaluatePostDto { StudentId = 1, MidtermGrade = 10, PreFinalGrade = 10, WeekTwelve = 20, FinalGrade = 29 } },
                    "CS101", Fall, "A");
                Assert.Equal(OperationStatus.Success, result.Status);
            }

            using var check = db.NewContext();
            var evaluation = await check.Evaluates.SingleAsync();
            Assert.Equal("F", evaluation.LetterGrade);
            Assert.Equal(0m, evaluation.PointsGrade);
            Assert.Equal(69m, evaluation.TotalGrade);
        }

        [Fact]
        public async Task PostGrades_StudentNotInGroup_IsNotFound_AndNothingSaved()
        {
            db.AddCourse("CS101", 3);
            db.AddGroup("CS101", Fall, "A");
            await Enroll("CS101", "A");

            using var context = db.NewContext();
            var result = await new InstructorRepository(context).PostGrades(
                new[]
                {
                    new EvaluatePostDto { StudentId = 1, MidtermGrade = 10, PreFinalGrade = 10, WeekTwelve = 20, FinalGrade = 60 },
                    new EvaluatePostDto { StudentId = 42, MidtermGrade = 10, PreFinalGrade = 10, WeekTwelve = 20, FinalGrade = 60 }
                },
                "CS101", Fall, "A");

            Assert.Equal(OperationStatus.NotFound, result.Status);
            using var check = db.NewContext();
            Assert.Equal("U", (await check.Evaluates.SingleAsync()).LetterGrade);
        }

        [Fact]
        public async Task TeachesCourseGroup_OnlyForOwnGroups()
        {
            db.AddCourse("CS101", 3);
            db.AddGroup("CS101", Fall, "A");

            using var context = db.NewContext();
            var repo = new InstructorRepository(context);

            Assert.True(await repo.TeachesCourseGroup(1, "CS101", Fall, "A"));
            Assert.False(await repo.TeachesCourseGroup(2, "CS101", Fall, "A"));
            Assert.False(await repo.TeachesCourseGroup(1, "CS101", Fall, "B"));
        }
    }
}
