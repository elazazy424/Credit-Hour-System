using CHS.BLL;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Testcontainers.MsSql;

namespace CHS.Tests
{
    /// <summary>
    /// Runs against a real SQL Server in Docker: applies the migrations and checks that seats are never oversold
    /// under concurrent requests. Skipped when Docker is not available (it runs in CI).
    /// </summary>
    public class SqlServerTests
    {
        [SkippableFact]
        public async Task Migrations_Apply_And_ConcurrentEnrollment_DoesNotOversell()
        {
            MsSqlContainer container;
            try
            {
                container = new MsSqlBuilder().Build();
                await container.StartAsync();
            }
            catch (Exception ex) when (Environment.GetEnvironmentVariable("CHS_DOCKER_TESTS") != "1")
            {
                Skip.If(true, "Could not start SQL Server in Docker: " + ex.Message);
                return;
            }

            await using var _ = container;
            var connectionString = container.GetConnectionString();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBusinessServices(new ConfigurationBuilder().Build());
            services.AddSingleton<IOptions<AcademicOptions>>(Options.Create(new AcademicOptions { RequireAdvisorApproval = false }));
            services.AddSingleton<ICurrentUserAccessor, TestUser>();
            services.AddScoped<AuditSaveChangesInterceptor>();
            services.AddDbContext<AppDbContext>((sp, o) => o.UseSqlServer(connectionString).AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()));
            await using var provider = services.BuildServiceProvider();

            int sectionId;
            List<int> studentIds;
            using (var scope = provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.MigrateAsync();

                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var department = new Department { Code = "D", Name = "Dept", Faculty = new Faculty { Code = "F", Name = "Fac" } };
                var program = new AcademicProgram { Code = "P", Name = "Prog", Department = department };
                var instructor = new Instructor { FullName = "I", Email = "i@u.edu", Rank = InstructorRank.Lecturer, Department = department };
                var semester = new Semester
                {
                    Name = "Now", Term = Term.Fall, Year = today.Year, StartDate = today, EndDate = today.AddDays(100),
                    RegistrationStart = today.AddDays(-1), RegistrationEnd = today.AddDays(10), AddDropDeadline = today.AddDays(10), WithdrawDeadline = today.AddDays(50)
                };
                var section = new Section { Course = new Course { Code = "C1", Title = "C1", CreditHours = 3, Department = department }, Semester = semester, Code = "01", Capacity = 3 };
                section.Meetings.Add(new SectionMeeting { Day = DayOfWeek.Sunday, StartTime = new(8, 0), EndTime = new(10, 0), Instructor = instructor, Room = new Room { Name = "R", Capacity = 50 } });
                var students = Enumerable.Range(1, 20).Select(i => new Student
                {
                    StudentNumber = $"S{i:000}", FullName = $"S{i}", Email = $"s{i}@u.edu", Program = program, AdmissionYear = today.Year
                }).ToList();
                db.AddRange(section);
                db.Students.AddRange(students);
                await db.SaveChangesAsync();
                sectionId = section.Id;
                studentIds = students.Select(s => s.Id).ToList();
            }

            var results = await Task.WhenAll(studentIds.Select(async id =>
            {
                using var scope = provider.CreateScope();
                return await scope.ServiceProvider.GetRequiredService<IRegistrationService>().EnrollAsync(id, new EnrollRequest { SectionId = sectionId });
            }));

            Assert.Equal(3, results.Count(r => r.Succeeded));
            using var check = provider.CreateScope();
            var checkDb = check.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(3, await checkDb.Sections.Where(s => s.Id == sectionId).Select(s => s.EnrolledCount).SingleAsync());
            Assert.Equal(3, await checkDb.Enrollments.CountAsync(e => e.SectionId == sectionId));
        }
    }
}
