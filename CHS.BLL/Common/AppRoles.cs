namespace CHS.BLL.Common
{
    public static class AppRoles
    {
        public const string Admin = "Admin";
        public const string Student = "Student";
        public const string Instructor = "Instructor";

        public const string StudentOrAdmin = Student + "," + Admin;
        public const string InstructorOrAdmin = Instructor + "," + Admin;

        public static readonly string[] All = { Admin, Student, Instructor };
    }

    /// <summary>Custom JWT claim types that link a login account to a domain record.</summary>
    public static class AppClaimTypes
    {
        public const string StudentId = "student_id";
        public const string InstructorId = "instructor_id";
    }
}
