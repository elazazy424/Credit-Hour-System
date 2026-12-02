using System.ComponentModel.DataAnnotations;

namespace Credit_Hours_System.Api.Dtos
{
    public class ForgetPasswordDto
    {
        [Required]
        [StringLength(256)]
        public string UserName { get; set; } = string.Empty;
    }
}
