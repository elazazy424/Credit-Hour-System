namespace Credit_Hours_System.Api.Dtos
{
    public class UserDto
    {
        public string? DisplayName { get; set; }
        public string? UserName { get; set; }
        public string? InstructorType { get; set; }
        public string Token { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
        public int? StudentId { get; set; }
        public int? InstructorId { get; set; }
        public IList<string> Roles { get; set; } = new List<string>();
    }
}
