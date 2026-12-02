using CHS.DAL;
using CHS.DAL.Entites;
using CHS.DAL.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CHS.Tests
{
    /// <summary>
    /// SQLite stores decimals as text and cannot compare them in SQL, so tests store them as doubles.
    /// Everything else uses the real model, including transactions and ExecuteUpdate.
    /// </summary>
    public sealed class TestContext : CreditHoursSystemContext
    {
        public TestContext(DbContextOptions<CreditHoursSystemContext> options) : base(options) { }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<decimal>().HaveConversion<double>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // SQL Server-only column types such as nvarchar(max) are not valid in SQLite.
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
            {
                if (property.GetColumnType()?.Contains("max", StringComparison.OrdinalIgnoreCase) == true)
                    property.SetColumnType("TEXT");
            }
        }
    }

    /// <summary>An in-memory SQLite database with a small seeded university.</summary>
    public sealed class TestDatabase : IDisposable
    {
        public const string Fall = "Fall 2026";
        public const string Spring = "Spring 2026";

        private readonly SqliteConnection connection;
        private readonly DbContextOptions<CreditHoursSystemContext> options;
        private int nextGroupId = 1;
        private int nextLectureId = 1;

        public TestDatabase()
        {
            connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
            options = new DbContextOptionsBuilder<CreditHoursSystemContext>().UseSqlite(connection).Options;

            using var context = NewContext();
            context.Database.EnsureCreated();

            context.Semesters.AddRange(
                new Semester { SemesterTitle = Spring, EndDate = "2099-06-30" },
                new Semester { SemesterTitle = Fall, EndDate = "2099-12-31" });
            context.TimeTables.AddRange(
                new TimeTable { Id = 1, Year = 2026, SemesterTitle = Spring },
                new TimeTable { Id = 2, Year = 2026, SemesterTitle = Fall });
            context.ClassRooms.Add(new ClassRoom { Id = 1, RoomName = "R1", Capacity = 30, classCategory = "Lecture" });
            context.Intervals.AddRange(
                new Interval { Id = 1, StartInterval = "08:00", EndInterval = "10:00" },
                new Interval { Id = 2, StartInterval = "10:00", EndInterval = "12:00" });
            context.Instructors.Add(new Professor { Id = 1, InstructorName = "Dr. Test" });
            context.Students.Add(new Student { Id = 1, Name = "Student One", FinishedHours = 0, AccumulativeGpa = 0 });
            context.SaveChanges();
        }

        public CreditHoursSystemContext NewContext() => new TestContext(options);

        public void AddCourse(string code, int creditHours, string? prerequisite = null)
        {
            using var context = NewContext();
            context.Courses.Add(new Course
            {
                CourseCode = code,
                CourseTitle = code + " title",
                CreditHours = creditHours,
                Description = "test",
                Mandatorness = "Mandatory",
                PrerequisiteCode = prerequisite
            });
            context.SaveChanges();
        }

        /// <summary>Adds a course group with one lecture and returns the group's id.</summary>
        public int AddGroup(string code, string semester, string group, int capacity = 10, string day = "Sunday", int intervalId = 1)
        {
            using var context = NewContext();
            var groupId = nextGroupId++;
            context.CourseGroups.Add(new CourseGroup
            {
                Id = groupId,
                CourseCode = code,
                SemesterTitle = semester,
                Group = group,
                Capacity = capacity,
                CurrentCapacity = 0
            });
            context.Lectures.Add(new Lecture
            {
                Id = nextLectureId++,
                Day = day,
                Type = "Lecture",
                InstructorId = 1,
                ClassRoomId = 1,
                TimeTableId = semester == Spring ? 1 : 2,
                CourseGroupId = groupId,
                IntervalIdFk = intervalId
            });
            context.SaveChanges();
            return groupId;
        }

        /// <summary>Records a finished (graded) course for the student.</summary>
        public void AddResult(int studentId, int groupId, string letter, decimal points)
        {
            using var context = NewContext();
            context.Evaluates.Add(new Evaluate
            {
                StudentId = studentId,
                CourseGroupId = groupId,
                InstructorId = 1,
                LetterGrade = letter,
                PointsGrade = points,
                FinalGrade = 40,
                TotalGrade = 80
            });
            context.SaveChanges();
        }

        public void Dispose() => connection.Dispose();
    }
}
