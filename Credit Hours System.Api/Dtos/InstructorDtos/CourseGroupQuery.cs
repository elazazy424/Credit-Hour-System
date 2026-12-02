using System.ComponentModel.DataAnnotations;

namespace Credit_Hours_System.Api.Dtos.InstructorDtos
{
    /// <summary>Identifies one course group (section) from the query string.</summary>
    public class CourseGroupQuery
    {
        [Required]
        [StringLength(5)]
        public string CourseCode { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string SemesterTitle { get; set; } = string.Empty;

        [Required]
        [StringLength(50)]
        public string Group { get; set; } = string.Empty;
    }
}
