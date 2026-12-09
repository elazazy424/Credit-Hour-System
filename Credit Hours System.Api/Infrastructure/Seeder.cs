using CHS.BLL.Common;
using CHS.BLL.Policies;
using CHS.BLL.Programs;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using CHS.DAL.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CHS.Api.Infrastructure
{
    /// <summary>
    /// Startup data: migrations (Database:MigrateOnStartup), the four roles, the first admin (SeedAdmin section),
    /// and optional demo data (Seed:DemoData, with logins only when Seed:DemoPassword is set).
    /// </summary>
    public static class Seeder
    {
        public static async Task RunAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
        {
            using var scope = services.CreateScope();
            var provider = scope.ServiceProvider;
            var db = provider.GetRequiredService<AppDbContext>();

            if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
            {
                logger.LogInformation("Applying database migrations.");
                await db.Database.MigrateAsync();
            }
            else if (configuration.GetValue<bool>("Database:EnsureCreated"))
            {
                // Tests only (SQLite): build the schema straight from the model.
                await db.Database.EnsureCreatedAsync();
            }

            var roles = provider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in AppRoles.All)
                if (!await roles.RoleExistsAsync(role))
                    await roles.CreateAsync(new IdentityRole(role));

            var users = provider.GetRequiredService<UserManager<AppUser>>();
            var admin = configuration.GetSection("SeedAdmin");
            if (!string.IsNullOrWhiteSpace(admin["UserName"]) && !string.IsNullOrWhiteSpace(admin["Password"]))
                await EnsureUserAsync(users, admin["UserName"]!, admin["Email"] ?? $"{admin["UserName"]}@example.edu", admin["Password"]!, "Administrator", AppRoles.Admin, logger);

            if (configuration.GetValue<bool>("Seed:DemoData") && !await db.Faculties.AnyAsync())
                await SeedDemoAsync(db, provider.GetRequiredService<ICatalogService>(), users, configuration["Seed:DemoPassword"], logger);
        }

        private static async Task<AppUser?> EnsureUserAsync(UserManager<AppUser> users, string userName, string email, string password,
            string displayName, string role, ILogger logger, Action<AppUser>? link = null)
        {
            var user = await users.FindByNameAsync(userName);
            if (user == null)
            {
                user = new AppUser { UserName = userName, Email = email, DisplayName = displayName, EmailConfirmed = true };
                link?.Invoke(user);
                var created = await users.CreateAsync(user, password);
                if (!created.Succeeded)
                {
                    logger.LogWarning("Could not create user {User}: {Errors}", userName, string.Join(" ", created.Errors.Select(e => e.Description)));
                    return null;
                }
            }
            if (!await users.IsInRoleAsync(user, role))
                await users.AddToRoleAsync(user, role);
            return user;
        }

        private static async Task SeedDemoAsync(AppDbContext db, ICatalogService catalog, UserManager<AppUser> users, string? demoPassword, ILogger logger)
        {
            logger.LogInformation("Seeding demo data.");
            var faculty = new Faculty { Code = "ENG", Name = "Faculty of Engineering" };
            var department = new Department { Code = "CSE", Name = "Computer Science and Engineering", Faculty = faculty };
            var program = new AcademicProgram
            {
                Code = "CS", Name = "Computer Science (BSc)", Department = department,
                RequiredCreditHours = 136, RequiredElectiveHours = 12, MinimumGraduationGpa = 2.0m
            };

            Course C(string code, string title, int hours) => new() { Code = code, Title = title, CreditHours = hours, Department = department };
            var math1 = C("MTH101", "Calculus I", 3);
            var math2 = C("MTH102", "Calculus II", 3);
            var prog1 = C("CSE101", "Introduction to Programming", 3);
            var prog2 = C("CSE102", "Object-Oriented Programming", 3);
            var lab2 = C("CSE102L", "Object-Oriented Programming Lab", 1);
            var ds = C("CSE201", "Data Structures", 3);
            var db1 = C("CSE221", "Database Systems", 3);
            var ai = C("CSE351", "Artificial Intelligence", 3);
            var courses = new[] { math1, math2, prog1, prog2, lab2, ds, db1, ai };
            db.Courses.AddRange(courses);

            db.CourseRequisites.AddRange(
                new CourseRequisite { Course = math2, RequiredCourse = math1 },
                new CourseRequisite { Course = prog2, RequiredCourse = prog1 },
                new CourseRequisite { Course = lab2, RequiredCourse = prog2, Type = RequisiteType.Corequisite },
                new CourseRequisite { Course = ds, RequiredCourse = prog2 },
                new CourseRequisite { Course = db1, RequiredCourse = prog1 },
                new CourseRequisite { Course = ai, RequiredCourse = ds });

            foreach (var course in courses)
                db.StudyPlanCourses.Add(new StudyPlanCourse
                {
                    Program = program, Course = course,
                    Category = course == ai ? CourseCategory.Elective : CourseCategory.Mandatory,
                    RecommendedLevel = course.Code[3] - '0'
                });

            var head = new Instructor { FullName = "Dr. Head of Department", Email = "head@example.edu", Rank = InstructorRank.Professor, Department = department };
            var lecturer = new Instructor { FullName = "Dr. Demo Lecturer", Email = "lecturer@example.edu", Rank = InstructorRank.AssistantProfessor, Department = department };
            db.Instructors.AddRange(head, lecturer);

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            // Bylaw arts. 8, 9 and 14: 15 weeks of study, add/drop in the first 2 weeks, withdrawal until the end of week 7.
            var start = today.AddDays(-7);
            var semester = new Semester
            {
                Name = $"Demo {today.Year}", Term = Term.Fall, Year = today.Year,
                StartDate = start, EndDate = start.AddDays(17 * 7),
                RegistrationStart = today.AddDays(-14), RegistrationEnd = CalendarPolicy.EndOfWeek(start, CalendarPolicy.AddDropWeeks),
                AddDropDeadline = CalendarPolicy.EndOfWeek(start, CalendarPolicy.AddDropWeeks),
                WithdrawDeadline = CalendarPolicy.EndOfWeek(start, CalendarPolicy.WithdrawLastWeek)
            };
            var hall = new Room { Name = "A101", Building = "A", Capacity = 120 };
            var lab = new Room { Name = "LAB1", Building = "B", Capacity = 30, Type = MeetingType.Lab };
            db.Rooms.AddRange(hall, lab);

            Section S(Course course, int capacity, DayOfWeek day, int hour, Room room, Instructor instructor, MeetingType type = MeetingType.Lecture)
            {
                var section = new Section { Course = course, Semester = semester, Code = "01", Capacity = capacity };
                section.Meetings.Add(new SectionMeeting
                {
                    Type = type, Day = day, StartTime = new TimeOnly(hour, 0), EndTime = new TimeOnly(hour + 2, 0), Room = room, Instructor = instructor
                });
                return section;
            }
            db.Sections.AddRange(
                S(math1, 100, DayOfWeek.Sunday, 8, hall, head),
                S(prog1, 100, DayOfWeek.Sunday, 10, hall, lecturer),
                S(prog2, 60, DayOfWeek.Monday, 8, hall, lecturer),
                S(lab2, 25, DayOfWeek.Monday, 12, lab, lecturer, MeetingType.Lab),
                S(db1, 2, DayOfWeek.Tuesday, 10, hall, head));

            var students = Enumerable.Range(1, 3).Select(i => new Student
            {
                StudentNumber = $"2026{i:0000}", FullName = $"Demo Student {i}", Email = $"student{i}@example.edu",
                Program = program, Advisor = lecturer, AdmissionYear = today.Year
            }).ToList();
            db.Students.AddRange(students);
            db.Programs.Add(program);
            db.Faculties.Add(faculty);
            await db.SaveChangesAsync();
            department.HeadInstructorId = head.Id; // separate save: department and head point at each other
            await db.SaveChangesAsync();

            // The CYS bylaw's program: 135 hours in six requirement groups, its courses, prerequisites and suggested plan.
            var cys = new Department { Code = "CYS", Name = "Cyber Security", FacultyId = faculty.Id };
            db.Departments.Add(cys);
            await db.SaveChangesAsync();
            var created = await CysProgram.CreateAsync(catalog, cys.Id);
            if (!created.Succeeded)
                logger.LogWarning("Could not create the CYS program: {Message}", created.Message);

            if (string.IsNullOrWhiteSpace(demoPassword))
            {
                logger.LogInformation("Seed:DemoPassword is not set, so no demo logins were created.");
                return;
            }

            await EnsureUserAsync(users, "registrar", "registrar@example.edu", demoPassword, "Registrar", AppRoles.Registrar, logger);
            await EnsureUserAsync(users, "head", head.Email, demoPassword, head.FullName, AppRoles.Instructor, logger, u => u.InstructorId = head.Id);
            await EnsureUserAsync(users, "lecturer", lecturer.Email, demoPassword, lecturer.FullName, AppRoles.Instructor, logger, u => u.InstructorId = lecturer.Id);
            foreach (var s in students)
                await EnsureUserAsync(users, s.StudentNumber, s.Email, demoPassword, s.FullName, AppRoles.Student, logger, u => u.StudentId = s.Id);
        }
    }
}
