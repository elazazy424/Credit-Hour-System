using System.ComponentModel.DataAnnotations;

namespace CHS.BLL.Dtos
{
    public sealed class LoginRequest
    {
        [Required, StringLength(256)] public string UserName { get; set; } = string.Empty;
        [Required, StringLength(100)] public string Password { get; set; } = string.Empty;
    }

    public sealed class RefreshRequest
    {
        [Required, StringLength(200)] public string RefreshToken { get; set; } = string.Empty;
    }

    public sealed class RegisterRequest
    {
        [Required, StringLength(256, MinimumLength = 3)] public string UserName { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
        [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = string.Empty;
        [Required, StringLength(200)] public string DisplayName { get; set; } = string.Empty;
    }

    public sealed class ForgotPasswordRequest
    {
        [Required, StringLength(256)] public string UserName { get; set; } = string.Empty;
    }

    public sealed class ResetPasswordRequest
    {
        [Required] public string Token { get; set; } = string.Empty;
        [Required, StringLength(256)] public string UserName { get; set; } = string.Empty;
        [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = string.Empty;
        [Required, Compare(nameof(Password))] public string ConfirmPassword { get; set; } = string.Empty;
    }

    public sealed class AssignUserRequest
    {
        [Required, StringLength(256)] public string UserName { get; set; } = string.Empty;
        [Required] public string Role { get; set; } = string.Empty;
        [Range(1, int.MaxValue)] public int? StudentId { get; set; }
        [Range(1, int.MaxValue)] public int? InstructorId { get; set; }
    }

    public sealed record TokenResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt, UserInfoDto User);

    public sealed record UserInfoDto(string Id, string UserName, string? DisplayName, string? Email,
        IReadOnlyList<string> Roles, int? StudentId, int? InstructorId);

    public sealed record NotificationDto(long Id, string Title, string Body, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
}
