using CHS.DAL.Entities;
using Microsoft.AspNetCore.Identity;

namespace CHS.DAL.Identity
{
    public class AppUser : IdentityUser
    {
        public string? DisplayName { get; set; }

        /// <summary>The student record this login belongs to.</summary>
        public int? StudentId { get; set; }
        public Student? Student { get; set; }

        /// <summary>The instructor record this login belongs to.</summary>
        public int? InstructorId { get; set; }
        public Instructor? Instructor { get; set; }

        /// <summary>Subject id from the university identity provider (SSO), when the account signs in that way.</summary>
        public string? ExternalSubject { get; set; }
    }
}
