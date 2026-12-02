using CHS.BLL.Common;
using System.Globalization;
using System.Security.Claims;

namespace Credit_Hours_System.Api.Authorization
{
    public static class ClaimsPrincipalExtensions
    {
        public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(AppRoles.Admin);

        public static int? GetStudentId(this ClaimsPrincipal user) => GetIntClaim(user, AppClaimTypes.StudentId);

        public static int? GetInstructorId(this ClaimsPrincipal user) => GetIntClaim(user, AppClaimTypes.InstructorId);

        /// <summary>Admins can act for any student; a student only for their own record.</summary>
        public static bool CanAccessStudent(this ClaimsPrincipal user, int studentId) =>
            user.IsAdmin() || user.GetStudentId() == studentId;

        /// <summary>Admins can act for any instructor; an instructor only for their own record.</summary>
        public static bool CanAccessInstructor(this ClaimsPrincipal user, int instructorId) =>
            user.IsAdmin() || user.GetInstructorId() == instructorId;

        private static int? GetIntClaim(ClaimsPrincipal user, string type)
        {
            var value = user.FindFirst(type)?.Value;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;
        }
    }
}
