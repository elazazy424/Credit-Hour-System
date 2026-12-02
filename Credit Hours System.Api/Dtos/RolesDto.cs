using System.ComponentModel.DataAnnotations;

namespace Credit_Hours_System.Api.Dtos
{
    public class RolesDto
    {
        [Required]
        [StringLength(100, MinimumLength = 2)]
        public string RoleName { get; set; } = string.Empty;
    }

    /// <summary>Links a login account to a role and, for students/instructors, to their record.</summary>
    public class AssignUserDto
    {
        [Required]
        [StringLength(256)]
        public string UserName { get; set; } = string.Empty;

        [Required]
        public string Role { get; set; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int? StudentId { get; set; }

        [Range(1, int.MaxValue)]
        public int? InstructorId { get; set; }
    }
}
