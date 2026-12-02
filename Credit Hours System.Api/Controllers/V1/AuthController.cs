using Asp.Versioning;
using CHS.Api.Authorization;
using CHS.Api.Infrastructure;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace CHS.Api.Controllers.V1
{
    /// <summary>Sign-in, token refresh, sign-out and password reset.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/auth")]
    public sealed class AuthController : ApiControllerBase
    {
        private readonly IAccountService accounts;
        public AuthController(IAccountService accounts) => this.accounts = accounts;

        private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

        /// <summary>Signs in with user name (or email) and password. Returns a short-lived access token and a refresh token.</summary>
        [HttpPost("login")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<TokenResponse>> Login(LoginRequest request, CancellationToken ct) =>
            FromResult(await accounts.LoginAsync(request, ClientIp, ct));

        /// <summary>Exchanges a refresh token for new tokens. Each refresh token works once; reusing one ends all sessions.</summary>
        [HttpPost("refresh")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
        public async Task<ActionResult<TokenResponse>> Refresh(RefreshRequest request, CancellationToken ct) =>
            FromResult(await accounts.RefreshAsync(request.RefreshToken, ClientIp, ct));

        /// <summary>Revokes the given refresh token, or every session of the user when none is given.</summary>
        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> Logout([FromBody] RefreshRequest? request, CancellationToken ct) =>
            FromResult(await accounts.LogoutAsync(User.GetUserId()!, request?.RefreshToken, ct));

        /// <summary>
        /// Exchanges a token from the university identity provider (Entra ID / OIDC) for API tokens.
        /// Call it with the provider's access token in the Authorization header. Only available when Sso:Authority is set.
        /// </summary>
        [HttpPost("sso/exchange")]
        [Authorize(AuthenticationSchemes = AuthSchemes.Sso)]
        [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
        public async Task<ActionResult<TokenResponse>> SsoExchange(CancellationToken ct)
        {
            var subject = User.FindFirstValue("oid") ?? User.FindFirstValue("sub");
            if (subject == null)
                return Failure(ResultStatus.Invalid, "The identity token has no subject.");
            var email = User.FindFirstValue("email") ?? User.FindFirstValue("preferred_username") ?? User.FindFirstValue("upn");
            return FromResult(await accounts.ExternalSignInAsync(subject, email, ClientIp, ct));
        }

        /// <summary>Sends a password-reset link by email. Always answers 204 so account names can't be probed.</summary>
        [HttpPost("forgot-password")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct) =>
            FromResult(await accounts.ForgotPasswordAsync(request, ct));

        /// <summary>Sets a new password with the token from the reset email. Signs the user out everywhere.</summary>
        [HttpPost("reset-password")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
            FromResult(await accounts.ResetPasswordAsync(request, ct));

        /// <summary>The signed-in user, their roles and linked student/instructor record.</summary>
        [HttpGet("me")]
        public async Task<ActionResult<UserInfoDto>> Me(CancellationToken ct) =>
            FromResult(await accounts.GetUserAsync(User.GetUserId()!, ct));
    }

    /// <summary>User accounts and roles (admins only).</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/users")]
    [Authorize(Policy = Policies.AdminOnly)]
    public sealed class UsersController : ApiControllerBase
    {
        private readonly IAccountService accounts;
        public UsersController(IAccountService accounts) => this.accounts = accounts;

        [HttpGet]
        public Task<PagedResult<UserInfoDto>> List([FromQuery] string? search, [FromQuery] PageRequest page, CancellationToken ct) =>
            accounts.GetUsersAsync(search, page, ct);

        [HttpGet("{id}")]
        public async Task<ActionResult<UserInfoDto>> Get(string id, CancellationToken ct) => FromResult(await accounts.GetUserAsync(id, ct));

        /// <summary>Creates a login. Give it a role (and link it to a student or instructor) with POST users/roles.</summary>
        [HttpPost]
        [ProducesResponseType<UserInfoDto>(StatusCodes.Status201Created)]
        public async Task<ActionResult<UserInfoDto>> Create(RegisterRequest request, CancellationToken ct) =>
            CreatedResult(await accounts.CreateUserAsync(request, ct), nameof(Get), u => new { id = u.Id, version = "1" });

        /// <summary>Adds a role to a user; Student and Instructor roles link the login to that record.</summary>
        [HttpPost("roles")]
        public async Task<ActionResult<UserInfoDto>> AssignRole(AssignUserRequest request, CancellationToken ct) =>
            FromResult(await accounts.AssignAsync(request, ct));

        [HttpGet("/api/v{version:apiVersion}/roles")]
        public IReadOnlyList<string> Roles() => AppRoles.All;
    }

    /// <summary>In-app notifications of the signed-in user.</summary>
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/notifications")]
    public sealed class NotificationsController : ApiControllerBase
    {
        private readonly INotificationService notifications;
        public NotificationsController(INotificationService notifications) => this.notifications = notifications;

        [HttpGet]
        public Task<IReadOnlyList<NotificationDto>> List([FromQuery] bool unreadOnly, CancellationToken ct) =>
            notifications.GetForUserAsync(User.GetUserId()!, unreadOnly, ct);

        [HttpPost("{id:long}/read")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> MarkRead(long id, CancellationToken ct) =>
            await notifications.MarkReadAsync(User.GetUserId()!, id, ct) ? NoContent() : Failure(ResultStatus.NotFound, "Notification not found.");
    }
}
