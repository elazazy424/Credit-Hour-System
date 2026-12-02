namespace CHS.BLL.Common
{
    public static class AppRoles
    {
        /// <summary>Full access, including user and role management.</summary>
        public const string Admin = "Admin";

        /// <summary>Registrar's office: catalog, semesters, sections, students, holds, publishing grades.</summary>
        public const string Registrar = "Registrar";

        /// <summary>Teaching staff. Department heads and advisors are instructors with extra relationships.</summary>
        public const string Instructor = "Instructor";

        public const string Student = "Student";

        public const string Staff = Admin + "," + Registrar;

        public static readonly string[] All = { Admin, Registrar, Instructor, Student };
    }

    /// <summary>Custom JWT claim types that link a login to a domain record.</summary>
    public static class AppClaimTypes
    {
        /// <summary>User id (standard JWT "sub").</summary>
        public const string Subject = "sub";
        public const string Name = "name";
        public const string Role = "role";
        public const string StudentId = "student_id";
        public const string InstructorId = "instructor_id";
    }
}
