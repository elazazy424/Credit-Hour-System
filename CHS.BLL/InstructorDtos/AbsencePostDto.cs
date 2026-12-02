using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.InstructorDtos
{
    public class AbsencePostDto : IValidatableObject
    {
        public const int MaxWeek = 16;

        [Range(1, int.MaxValue)]
        public int StudentId { get; set; }

        [Required]
        public IEnumerable<int> Week { get; set; } = new List<int>();

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Week.Any(w => w < 1 || w > MaxWeek))
                yield return new ValidationResult($"Week numbers must be between 1 and {MaxWeek}.", new[] { nameof(Week) });
        }
    }
}
