using System.Data.Common;
using CHS.BLL;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CHS.Tests
{
    /// <summary>
    /// The in-memory provider runs any LINQ in C#, so it can't catch queries SQL Server can't translate (for example a
    /// filter on a record built by its constructor). These tests use the real SQL Server provider pointed at a closed
    /// port: EF Core translates the query first and only then fails to connect. A connection error (DbException)
    /// means the query translated; an InvalidOperationException means it didn't. No Docker or database needed.
    /// </summary>
    public class SqlTranslationTests
    {
        private const string Unreachable = "Server=tcp:127.0.0.1,1;Database=None;User Id=x;Password=x;Connect Timeout=1;TrustServerCertificate=True";

        public static TheoryData<string> Queries => new()
        {
            "faculties", "departments", "department", "programs", "program", "courses", "course",
            "students", "student", "instructors", "semesters", "rooms", "sections", "section",
        };

        [Theory]
        [MemberData(nameof(Queries))]
        public async Task Read_queries_translate_to_sql(string name)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBusinessServices(new ConfigurationBuilder().Build());
            services.AddSingleton<ICurrentUserAccessor, TestUser>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlServer(Unreachable));
            await using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var sp = scope.ServiceProvider;
            var catalog = sp.GetRequiredService<ICatalogService>();
            var people = sp.GetRequiredService<IPeopleService>();
            var scheduling = sp.GetRequiredService<ISchedulingService>();
            var page = new PageRequest();

            Func<Task> query = name switch
            {
                "faculties" => () => catalog.GetFacultiesAsync(),
                "departments" => () => catalog.GetDepartmentsAsync(1),
                "department" => () => catalog.GetDepartmentAsync(1),
                "programs" => () => catalog.GetProgramsAsync(1),
                "program" => () => catalog.GetProgramAsync(1),
                "courses" => () => catalog.GetCoursesAsync(new CourseQuery { Search = "CSE", DepartmentId = 1, IsActive = true }, page),
                "course" => () => catalog.GetCourseAsync(1),
                "students" => () => people.GetStudentsAsync(new StudentQuery { Search = "a", ProgramId = 1 }, page),
                "student" => () => people.GetStudentAsync(1),
                "instructors" => () => people.GetInstructorsAsync(1, "a", page),
                "semesters" => () => scheduling.GetSemestersAsync(),
                "rooms" => () => scheduling.GetRoomsAsync(),
                "sections" => () => scheduling.GetSectionsAsync(new SectionQuery { SemesterId = 1 }, page),
                "section" => () => scheduling.GetSectionAsync(1),
                _ => throw new ArgumentOutOfRangeException(nameof(name)),
            };

            var error = await Record.ExceptionAsync(query);
            Assert.IsAssignableFrom<DbException>(error);
        }
    }
}
