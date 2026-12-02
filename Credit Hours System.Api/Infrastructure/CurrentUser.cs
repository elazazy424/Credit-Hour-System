using CHS.BLL.Common;
using CHS.DAL;
using System.Security.Claims;

namespace CHS.Api.Infrastructure
{
    public static class ClaimsPrincipalExtensions
    {
        public static string? GetUserId(this ClaimsPrincipal user) => user.FindFirstValue(AppClaimTypes.Subject);

        public static int? GetStudentId(this ClaimsPrincipal user) =>
            int.TryParse(user.FindFirstValue(AppClaimTypes.StudentId), out var id) ? id : null;

        public static int? GetInstructorId(this ClaimsPrincipal user) =>
            int.TryParse(user.FindFirstValue(AppClaimTypes.InstructorId), out var id) ? id : null;

        public static bool IsStaff(this ClaimsPrincipal user) => user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Registrar);
    }

    /// <summary>Who is making the current request, for the audit log.</summary>
    public sealed class HttpCurrentUserAccessor : ICurrentUserAccessor
    {
        private readonly IHttpContextAccessor accessor;

        public HttpCurrentUserAccessor(IHttpContextAccessor accessor) => this.accessor = accessor;

        public string? UserId => accessor.HttpContext?.User.GetUserId();

        public string? UserName => accessor.HttpContext?.User.Identity?.Name
                                   ?? (accessor.HttpContext == null ? "system" : null);
    }
}
