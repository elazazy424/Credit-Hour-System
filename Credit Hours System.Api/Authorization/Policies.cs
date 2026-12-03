using CHS.Api.Infrastructure;
using CHS.BLL.Common;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace CHS.Api.Authorization
{
    public static class Policies
    {
        // Role policies
        public const string Staff = "Staff";
        public const string AdminOnly = "AdminOnly";
        public const string Teaching = "Teaching";

        // Resource policies (checked in the action with the id from the route)
        public const string ViewStudent = "ViewStudent";
        public const string ActAsStudent = "ActAsStudent";
        public const string TeachSection = "TeachSection";
        public const string SubmitSectionGrades = "SubmitSectionGrades";
        public const string HeadOfSectionDepartment = "HeadOfSectionDepartment";
        public const string AdviseEnrollment = "AdviseEnrollment";

        public static void Add(AuthorizationOptions options)
        {
            options.AddPolicy(Staff, p => p.RequireRole(AppRoles.Admin, AppRoles.Registrar));
            options.AddPolicy(AdminOnly, p => p.RequireRole(AppRoles.Admin));
            options.AddPolicy(Teaching, p => p.RequireRole(AppRoles.Admin, AppRoles.Registrar, AppRoles.Instructor));

            options.AddPolicy(ViewStudent, p => p.AddRequirements(new StudentAccessRequirement(allowAdvisor: true)));
            options.AddPolicy(ActAsStudent, p => p.AddRequirements(new StudentAccessRequirement(allowAdvisor: false)));
            options.AddPolicy(TeachSection, p => p.AddRequirements(new SectionAccessRequirement(SectionRole.Instructor)));
            options.AddPolicy(SubmitSectionGrades, p => p.AddRequirements(new SectionAccessRequirement(SectionRole.GradeSubmitter)));
            options.AddPolicy(HeadOfSectionDepartment, p => p.AddRequirements(new SectionAccessRequirement(SectionRole.DepartmentHead)));
            options.AddPolicy(AdviseEnrollment, p => p.AddRequirements(new EnrollmentAdvisorRequirement()));
        }
    }

    public sealed record StudentResource(int StudentId);
    public sealed record SectionResource(int SectionId);
    public sealed record EnrollmentResource(int EnrollmentId);

    /// <summary>Staff, the student themself, and (when allowed) the student's academic advisor.</summary>
    public sealed class StudentAccessRequirement : IAuthorizationRequirement
    {
        public StudentAccessRequirement(bool allowAdvisor) => AllowAdvisor = allowAdvisor;
        public bool AllowAdvisor { get; }
    }

    public sealed class StudentAccessHandler : AuthorizationHandler<StudentAccessRequirement, StudentResource>
    {
        private readonly AppDbContext db;
        public StudentAccessHandler(AppDbContext db) => this.db = db;

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, StudentAccessRequirement requirement, StudentResource resource)
        {
            var user = context.User;
            if (user.IsStaff() || user.GetStudentId() == resource.StudentId)
            {
                context.Succeed(requirement);
                return;
            }

            if (requirement.AllowAdvisor && user.GetInstructorId() is int instructorId &&
                await db.Students.AnyAsync(s => s.Id == resource.StudentId && s.AdvisorId == instructorId))
                context.Succeed(requirement);
        }
    }

    public enum SectionRole { Instructor, GradeSubmitter, DepartmentHead }

    /// <summary>
    /// Instructor: staff, or an instructor who teaches a meeting of the section.
    /// GradeSubmitter: the same, except teaching assistants, who take attendance and enter marks but don't submit grades.
    /// DepartmentHead: admin, or the head of the course's department.
    /// </summary>
    public sealed class SectionAccessRequirement : IAuthorizationRequirement
    {
        public SectionAccessRequirement(SectionRole role) => Role = role;
        public SectionRole Role { get; }
    }

    public sealed class SectionAccessHandler : AuthorizationHandler<SectionAccessRequirement, SectionResource>
    {
        private readonly AppDbContext db;
        public SectionAccessHandler(AppDbContext db) => this.db = db;

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, SectionAccessRequirement requirement, SectionResource resource)
        {
            var user = context.User;
            if (requirement.Role != SectionRole.DepartmentHead && user.IsStaff() || user.IsInRole(AppRoles.Admin))
            {
                context.Succeed(requirement);
                return;
            }

            if (user.GetInstructorId() is not int instructorId)
                return;

            var allowed = requirement.Role switch
            {
                SectionRole.Instructor => await TeachesAsync(resource.SectionId, instructorId),
                SectionRole.GradeSubmitter => await TeachesAsync(resource.SectionId, instructorId) &&
                    !await db.Instructors.AnyAsync(i => i.Id == instructorId && i.Rank == InstructorRank.TeachingAssistant),
                _ => await db.Sections.AnyAsync(s => s.Id == resource.SectionId && s.Course!.Department!.HeadInstructorId == instructorId),
            };
            if (allowed)
                context.Succeed(requirement);
        }

        private Task<bool> TeachesAsync(int sectionId, int instructorId) =>
            db.SectionMeetings.AnyAsync(m => m.SectionId == sectionId && m.InstructorId == instructorId);
    }

    /// <summary>Staff, or the advisor of the student who owns the enrollment.</summary>
    public sealed class EnrollmentAdvisorRequirement : IAuthorizationRequirement { }

    public sealed class EnrollmentAdvisorHandler : AuthorizationHandler<EnrollmentAdvisorRequirement, EnrollmentResource>
    {
        private readonly AppDbContext db;
        public EnrollmentAdvisorHandler(AppDbContext db) => this.db = db;

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, EnrollmentAdvisorRequirement requirement, EnrollmentResource resource)
        {
            if (context.User.IsStaff())
            {
                context.Succeed(requirement);
                return;
            }

            if (context.User.GetInstructorId() is int instructorId &&
                await db.Enrollments.AnyAsync(e => e.Id == resource.EnrollmentId && e.Student!.AdvisorId == instructorId))
                context.Succeed(requirement);
        }
    }

    /// <summary>
    /// Lets a machine client in with the "X-Api-Key" header matching a configured key (e.g. Power BI, the finance system),
    /// or a signed-in user in one of the given roles. An empty configured key disables key access.
    /// </summary>
    public sealed class ApiKeyAttribute : TypeFilterAttribute
    {
        public ApiKeyAttribute(string configurationKey, params string[] roles) : base(typeof(ApiKeyFilter))
        {
            Arguments = new object[] { configurationKey, roles };
        }
    }

    public sealed class ApiKeyFilter : IAuthorizationFilter
    {
        public const string HeaderName = "X-Api-Key";
        private readonly IConfiguration configuration;
        private readonly string configurationKey;
        private readonly string[] roles;

        public ApiKeyFilter(IConfiguration configuration, string configurationKey, string[] roles)
        {
            this.configuration = configuration;
            this.configurationKey = configurationKey;
            this.roles = roles;
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            var user = context.HttpContext.User;
            if (user.Identity?.IsAuthenticated == true && roles.Any(user.IsInRole))
                return;

            var configured = configuration[configurationKey];
            var provided = context.HttpContext.Request.Headers[HeaderName].ToString();
            if (!string.IsNullOrEmpty(configured) && !string.IsNullOrEmpty(provided) &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(configured), Encoding.UTF8.GetBytes(provided)))
                return;

            context.Result = user.Identity?.IsAuthenticated == true ? new ForbidResult() : new UnauthorizedResult();
        }
    }
}
