using CHS.BLL;
using CHS.BLL.Common;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CHS.Tests
{
    /// <summary>
    /// The real model on SQLite. SQLite can't compare decimals or DateTimeOffsets in SQL and doesn't know nvarchar(max),
    /// so those are stored as double / binary / TEXT here. Row versions are never generated, but the concurrency
    /// check still runs (WHERE RowVersion IS NULL).
    /// </summary>
    public sealed class SqliteAppDbContext : AppDbContext
    {
        public SqliteAppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        protected override void ConfigureConventions(ModelConfigurationBuilder builder)
        {
            base.ConfigureConventions(builder);
            builder.Properties<decimal>().HaveConversion<double>();
            builder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
            builder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
                if (property.GetColumnType()?.Contains("max", StringComparison.OrdinalIgnoreCase) == true)
                    property.SetColumnType("TEXT");
        }

        public static DbContextOptions<AppDbContext> Options(SqliteConnection connection, IServiceProvider? services = null)
        {
            var builder = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection);
            if (services?.GetService<AuditSaveChangesInterceptor>() is { } audit)
                builder.AddInterceptors(audit);
            return builder.Options;
        }
    }

    public sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
        public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);
    }

    public sealed class TestUser : ICurrentUserAccessor
    {
        public string? UserId { get; set; } = "test-user";
        public string? UserName { get; set; } = "tester";
    }

    /// <summary>
    /// A small university on in-memory SQLite with the business services wired as in the API:
    /// one faculty/department/program, an advisor and a department head, a current Fall semester
    /// with open registration, a finished Spring semester, rooms, courses with a prerequisite chain and a corequisite.
    /// </summary>
    public sealed class TestUniversity : IDisposable
    {
        private readonly SqliteConnection connection;
        private readonly ServiceProvider provider;

        public TestClock Clock { get; } = new() { Now = new DateTimeOffset(2026, 9, 10, 9, 0, 0, TimeSpan.Zero) };
        public AcademicOptions Academic { get; } = new() { RequireAdvisorApproval = false };

        public int DepartmentId, ProgramId, HeadId, AdvisorId, OtherInstructorId, HallId, SmallRoomId;
        public int FallId, SpringId, SummerId;
        public int Math1, Math2, Prog1, Prog2, Prog2Lab, Physics, Art;

        public TestUniversity()
        {
            connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();

            var services = new ServiceCollection();
            services.AddLogging(l => l.SetMinimumLevel(LogLevel.Warning));
            services.AddBusinessServices(new ConfigurationBuilder().Build());
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IOptions<AcademicOptions>>(Options.Create(Academic));
            services.AddSingleton<ICurrentUserAccessor, TestUser>();
            services.AddScoped<AuditSaveChangesInterceptor>();
            services.AddScoped<AppDbContext>(sp => new SqliteAppDbContext(SqliteAppDbContext.Options(connection, sp)));
            provider = services.BuildServiceProvider();

            using var db = NewContext();
            db.Database.EnsureCreated();
            Seed(db);
        }

        public AppDbContext NewContext() => new SqliteAppDbContext(SqliteAppDbContext.Options(connection));

        /// <summary>A fresh DI scope, like one HTTP request.</summary>
        public T Service<T>() where T : notnull => provider.CreateScope().ServiceProvider.GetRequiredService<T>();

        private void Seed(AppDbContext db)
        {
            var faculty = new Faculty { Code = "ENG", Name = "Engineering" };
            var department = new Department { Code = "CSE", Name = "Computer Science", Faculty = faculty };
            var program = new AcademicProgram { Code = "CS", Name = "Computer Science", Department = department, RequiredCreditHours = 12, RequiredElectiveHours = 3 };
            var head = new Instructor { FullName = "Head", Email = "head@u.edu", Rank = InstructorRank.Professor, Department = department };
            var advisor = new Instructor { FullName = "Advisor", Email = "advisor@u.edu", Rank = InstructorRank.Lecturer, Department = department };
            var other = new Instructor { FullName = "Other", Email = "other@u.edu", Rank = InstructorRank.Lecturer, Department = department };
            db.AddRange(faculty, department, program, head, advisor, other);
            db.SaveChanges();
            department.HeadInstructor = head; // second save: department and head point at each other

            var hall = new Room { Name = "HALL", Capacity = 200 };
            var small = new Room { Name = "SMALL", Capacity = 10 };
            db.Rooms.AddRange(hall, small);

            var fall = new Semester
            {
                Name = "Fall 2026", Term = Term.Fall, Year = 2026,
                StartDate = new(2026, 9, 1), EndDate = new(2026, 12, 31),
                RegistrationStart = new(2026, 8, 20), RegistrationEnd = new(2026, 9, 20),
                AddDropDeadline = new(2026, 9, 15), WithdrawDeadline = new(2026, 11, 15)
            };
            var spring = new Semester
            {
                Name = "Spring 2026", Term = Term.Spring, Year = 2026,
                StartDate = new(2026, 2, 1), EndDate = new(2026, 6, 15),
                RegistrationStart = new(2026, 1, 15), RegistrationEnd = new(2026, 2, 10),
                AddDropDeadline = new(2026, 2, 7), WithdrawDeadline = new(2026, 4, 1)
            };
            var summer = new Semester
            {
                Name = "Summer 2026", Term = Term.Summer, Year = 2026,
                StartDate = new(2026, 9, 1), EndDate = new(2026, 9, 30),
                RegistrationStart = new(2026, 9, 1), RegistrationEnd = new(2026, 9, 20),
                AddDropDeadline = new(2026, 9, 12), WithdrawDeadline = new(2026, 9, 20)
            };
            db.Semesters.AddRange(fall, spring, summer);

            Course C(string code, int hours) => new() { Code = code, Title = code + " title", CreditHours = hours, Department = department };
            var math1 = C("MTH101", 3); var math2 = C("MTH102", 3); var prog1 = C("CSE101", 3); var prog2 = C("CSE102", 3);
            var lab = C("CSE102L", 1); var physics = C("PHY101", 3); var art = C("ART101", 3);
            db.Courses.AddRange(math1, math2, prog1, prog2, lab, physics, art);
            db.CourseRequisites.AddRange(
                new CourseRequisite { Course = math2, RequiredCourse = math1 },
                new CourseRequisite { Course = prog2, RequiredCourse = prog1 },
                new CourseRequisite { Course = lab, RequiredCourse = prog2, Type = RequisiteType.Corequisite });
            db.StudyPlanCourses.AddRange(
                new StudyPlanCourse { Program = program, Course = math1, Category = CourseCategory.Mandatory },
                new StudyPlanCourse { Program = program, Course = prog1, Category = CourseCategory.Mandatory },
                new StudyPlanCourse { Program = program, Course = physics, Category = CourseCategory.Mandatory },
                new StudyPlanCourse { Program = program, Course = art, Category = CourseCategory.Elective });
            db.SaveChanges();

            (DepartmentId, ProgramId, HeadId, AdvisorId, OtherInstructorId) = (department.Id, program.Id, head.Id, advisor.Id, other.Id);
            (HallId, SmallRoomId, FallId, SpringId, SummerId) = (hall.Id, small.Id, fall.Id, spring.Id, summer.Id);
            (Math1, Math2, Prog1, Prog2, Prog2Lab, Physics, Art) = (math1.Id, math2.Id, prog1.Id, prog2.Id, lab.Id, physics.Id, art.Id);
        }

        public int AddStudent(string number, int? advisorId = null)
        {
            using var db = NewContext();
            var student = new Student
            {
                StudentNumber = number, FullName = "Student " + number, Email = number + "@u.edu",
                ProgramId = ProgramId, AdvisorId = advisorId, AdmissionYear = 2025
            };
            db.Students.Add(student);
            db.SaveChanges();
            return student.Id;
        }

        /// <summary>Adds a section with one 2-hour meeting taught by the head (or the given instructor).</summary>
        public int AddSection(int courseId, int semesterId, int capacity = 30, DayOfWeek day = DayOfWeek.Sunday, int hour = 8,
            string code = "01", int? instructorId = null, int? roomId = null)
        {
            using var db = NewContext();
            var section = new Section { CourseId = courseId, SemesterId = semesterId, Code = code, Capacity = capacity };
            section.Meetings.Add(new SectionMeeting
            {
                Day = day, StartTime = new TimeOnly(hour, 0), EndTime = new TimeOnly(hour + 2, 0),
                RoomId = roomId ?? HallId, InstructorId = instructorId ?? HeadId
            });
            db.Sections.Add(section);
            db.SaveChanges();
            return section.Id;
        }

        /// <summary>Adds a past semester (Fall starts in September, Spring in February, Summer in July).</summary>
        public int AddSemester(Term term, int year)
        {
            using var db = NewContext();
            var start = new DateOnly(year, term == Term.Fall ? 9 : term == Term.Spring ? 2 : 7, 1);
            var semester = new Semester
            {
                Name = $"{term} {year}", Term = term, Year = year, StartDate = start, EndDate = start.AddMonths(4),
                RegistrationStart = start.AddDays(-10), RegistrationEnd = start.AddDays(10),
                AddDropDeadline = start.AddDays(14), WithdrawDeadline = start.AddMonths(2)
            };
            db.Semesters.Add(semester);
            db.SaveChanges();
            return semester.Id;
        }

        /// <summary>Records a finished course (published grade) for a student, as the grading workflow would.</summary>
        public void AddCompleted(int studentId, int courseId, LetterGrade letter, decimal points, int? semesterId = null)
        {
            var sectionId = AddSection(courseId, semesterId ?? SpringId, code: "P" + Guid.NewGuid().ToString("N")[..6], hour: 18);
            using var db = NewContext();
            db.Sections.Find(sectionId)!.GradeStatus = GradeStatus.Published;
            db.Enrollments.Add(new Enrollment
            {
                StudentId = studentId, SectionId = sectionId, Status = EnrollmentStatus.Completed,
                Letter = letter, GradePoints = points, RequestedAt = Clock.Now
            });
            db.SaveChanges();
        }

        public void Dispose()
        {
            provider.Dispose();
            connection.Dispose();
        }
    }
}
