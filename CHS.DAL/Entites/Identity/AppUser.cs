using Microsoft.AspNetCore.Identity;

namespace CHS.DAL.Entites.Identity
{
    public class AppUser : IdentityUser
    {
        public string? DisplayName { get; set; }
        public string? InstructorType { get; set; }

        /// <summary>The Student record this login belongs to (set by an admin).</summary>
        public int? StudentId { get; set; }

        /// <summary>The Instructor record this login belongs to (set by an admin).</summary>
        public int? InstructorId { get; set; }
    }
}
