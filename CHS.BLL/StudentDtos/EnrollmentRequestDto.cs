using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.StudentDtos
{
    public class EnrollmentRequestDto
    {
        [Range(1, int.MaxValue)]
        public int StudentId { get; set; }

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
