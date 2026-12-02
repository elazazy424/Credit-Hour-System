using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.DAL;
using CHS.DAL.Entities;
using CHS.DAL.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace CHS.BLL.Services
{
    public sealed class AccountOptions
    {
        /// <summary>Lifetime of an access token.</summary>
        public int AccessTokenMinutes { get; set; } = 15;

        /// <summary>Lifetime of a refresh token.</summary>
        public int RefreshTokenDays { get; set; } = 14;

        /// <summary>Front-end page that receives the reset token (â€¦?user=&amp;token=).</summary>
        public string PasswordResetUrl { get; set; } = "https://localhost/reset-password";
    }

    /// <summary>Creates signed access tokens (implemented in the API, which owns the signing keys).</summary>
    public interface IAccessTokenFactory
    {
        string Create(IEnumerable<Claim> claims, DateTimeOffset expiresAt);
    }

    public interface IAccountService
    {
        Task<Result<TokenResponse>> LoginAsync(LoginRequest request, string? ip, CancellationToken ct = default);
        Task<Result<TokenResponse>> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default);
        Task<Result> LogoutAsync(string userId, string? refreshToken, CancellationToken ct = default);

        /// <summary>Exchanges a sign-in at the university identity provider (OIDC / Entra ID) for API tokens.</summary>
        Task<Result<TokenResponse>> ExternalSignInAsync(string subject, string? email, string? ip, CancellationToken ct = default);

        Task<Result<UserInfoDto>> CreateUserAsync(RegisterRequest request, CancellationToken ct = default);
        Task<Result<UserInfoDto>> AssignAsync(AssignUserRequest request, CancellationToken ct = default);
        Task<Result<UserInfoDto>> GetUserAsync(string userId, CancellationToken ct = default);
        Task<PagedResult<UserInfoDto>> GetUsersAsync(string? search, PageRequest page, CancellationToken ct = default);

        /// <summary>Always succeeds so callers can't discover which accounts exist.</summary>
        Task<Result> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default);
        Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default);
    }

    public sealed class AccountService : IAccountService
    {
        private readonly AppDbContext db;
        private readonly UserManager<AppUser> users;
        private readonly IAccessTokenFactory tokens;
        private readonly IOutbox outbox;
        private readonly TimeProvider clock;
        private readonly AccountOptions options;

        public AccountService(AppDbContext db, UserManager<AppUser> users, IAccessTokenFactory tokens, IOutbox outbox,
            TimeProvider clock, IOptions<AccountOptions> options)
        {
            this.db = db;
            this.users = users;
            this.tokens = tokens;
            this.outbox = outbox;
            this.clock = clock;
            this.options = options.Value;
        }

        private const string InvalidLogin = "Invalid user name or password.";

        public async Task<Result<TokenResponse>> LoginAsync(LoginRequest request, string? ip, CancellationToken ct = default)
        {
            var user = await users.FindByNameAsync(request.UserName) ?? await users.FindByEmailAsync(request.UserName);
            if (user == null)
                return Result<TokenResponse>.Invalid(InvalidLogin);

            if (await users.IsLockedOutAsync(user))
                return Result<TokenResponse>.Forbidden("The account is locked after too many failed attempts. Try again later.");

            if (!await users.CheckPasswordAsync(user, request.Password))
            {
                await users.AccessFailedAsync(user);
                return Result<TokenResponse>.Invalid(InvalidLogin);
            }

            await users.ResetAccessFailedCountAsync(user);
            return Result<TokenResponse>.Ok(await IssueAsync(user, ip, ct));
        }

        public async Task<Result<TokenResponse>> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default)
        {
            var now = clock.GetUtcNow();
            var hash = Hash(refreshToken);
            var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
            if (stored == null)
                return Result<TokenResponse>.Invalid("Invalid refresh token.");

            if (stored.RevokedAt != null)
            {
                // A rotated token was used again: it was probably stolen. End every session of the user.
                if (stored.ReplacedByHash != null)
                    await RevokeAllAsync(stored.UserId, now, ct);
                return Result<TokenResponse>.Invalid("Invalid refresh token.");
            }
            if (stored.ExpiresAt <= now)
                return Result<TokenResponse>.Invalid("The refresh token has expired. Sign in again.");

            var user = await users.FindByIdAsync(stored.UserId);
            if (user == null || await users.IsLockedOutAsync(user))
                return Result<TokenResponse>.Invalid("Invalid refresh token.");

            var response = await IssueAsync(user, ip, ct, replacing: stored);
            return Result<TokenResponse>.Ok(response);
        }

        public async Task<Result> LogoutAsync(string userId, string? refreshToken, CancellationToken ct = default)
        {
            var now = clock.GetUtcNow();
            if (string.IsNullOrEmpty(refreshToken))
            {
                await RevokeAllAsync(userId, now, ct);
                return Result.Ok();
            }

            var hash = Hash(refreshToken);
            var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);
            if (stored is { RevokedAt: null })
            {
                stored.RevokedAt = now;
                await db.SaveChangesAsync(ct);
            }
            return Result.Ok();
        }

        public async Task<Result<TokenResponse>> ExternalSignInAsync(string subject, string? email, string? ip, CancellationToken ct = default)
        {
            var user = await users.Users.FirstOrDefaultAsync(u => u.ExternalSubject == subject, ct);
            if (user == null && !string.IsNullOrEmpty(email))
            {
                // First SSO sign-in: link the account the registrar created with the same email.
                user = await users.FindByEmailAsync(email);
                if (user is { ExternalSubject: null })
                {
                    user.ExternalSubject = subject;
                    await users.UpdateAsync(user);
                }
                else
                {
                    user = null;
                }
            }

            if (user == null)
                return Result<TokenResponse>.Forbidden("No account is linked to this university sign-in. Contact the registrar.");
            if (await users.IsLockedOutAsync(user))
                return Result<TokenResponse>.Forbidden("The account is locked.");

            return Result<TokenResponse>.Ok(await IssueAsync(user, ip, ct));
        }

        public async Task<Result<UserInfoDto>> CreateUserAsync(RegisterRequest request, CancellationToken ct = default)
        {
            var user = new AppUser { UserName = request.UserName.Trim(), Email = request.Email.Trim(), DisplayName = request.DisplayName.Trim() };
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
                return Fail(created);
            return Result<UserInfoDto>.Created(await ToDtoAsync(user));
        }

        public async Task<Result<UserInfoDto>> AssignAsync(AssignUserRequest request, CancellationToken ct = default)
        {
            if (!AppRoles.All.Contains(request.Role))
                return Result<UserInfoDto>.Invalid($"Role must be one of: {string.Join(", ", AppRoles.All)}.");

            var user = await users.FindByNameAsync(request.UserName);
            if (user == null)
                return Result<UserInfoDto>.NotFound("User not found.");

            if (request.Role == AppRoles.Student)
            {
                if (request.StudentId is not int studentId || !await db.Students.AnyAsync(s => s.Id == studentId, ct))
                    return Result<UserInfoDto>.Invalid("A valid StudentId is required for the Student role.");
                if (await users.Users.AnyAsync(u => u.StudentId == studentId && u.Id != user.Id, ct))
                    return Result<UserInfoDto>.Conflict("That student is already linked to another account.");
                user.StudentId = studentId;
            }
            if (request.Role == AppRoles.Instructor)
            {
                if (request.InstructorId is not int instructorId || !await db.Instructors.AnyAsync(i => i.Id == instructorId, ct))
                    return Result<UserInfoDto>.Invalid("A valid InstructorId is required for the Instructor role.");
                if (await users.Users.AnyAsync(u => u.InstructorId == instructorId && u.Id != user.Id, ct))
                    return Result<UserInfoDto>.Conflict("That instructor is already linked to another account.");
                user.InstructorId = instructorId;
            }

            var updated = await users.UpdateAsync(user);
            if (!updated.Succeeded)
                return Fail(updated);

            if (!await users.IsInRoleAsync(user, request.Role))
            {
                var added = await users.AddToRoleAsync(user, request.Role);
                if (!added.Succeeded)
                    return Fail(added);
            }

            // Roles are in the access token: make the user sign in again to pick up the change.
            await RevokeAllAsync(user.Id, clock.GetUtcNow(), ct);
            return Result<UserInfoDto>.Ok(await ToDtoAsync(user));
        }

        public async Task<Result<UserInfoDto>> GetUserAsync(string userId, CancellationToken ct = default)
        {
            var user = await users.FindByIdAsync(userId);
            return user == null ? Result<UserInfoDto>.NotFound("User not found.") : Result<UserInfoDto>.Ok(await ToDtoAsync(user));
        }

        public async Task<PagedResult<UserInfoDto>> GetUsersAsync(string? search, PageRequest page, CancellationToken ct = default)
        {
            var query = users.Users.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(u => u.UserName!.Contains(search) || u.Email!.Contains(search) || u.DisplayName!.Contains(search));

            var paged = await query.OrderBy(u => u.UserName).ToPagedAsync(page, ct);
            var ids = paged.Items.Select(u => u.Id).ToList();
            var roles = await (from ur in db.UserRoles
                               join r in db.Roles on ur.RoleId equals r.Id
                               where ids.Contains(ur.UserId)
                               select new { ur.UserId, r.Name }).ToListAsync(ct);

            return new PagedResult<UserInfoDto>(paged.Items.Select(u => new UserInfoDto(u.Id, u.UserName!, u.DisplayName, u.Email,
                    roles.Where(r => r.UserId == u.Id).Select(r => r.Name!).Order().ToList(), u.StudentId, u.InstructorId)).ToList(),
                paged.Page, paged.PageSize, paged.TotalCount);
        }

        public async Task<Result> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default)
        {
            var user = await users.FindByNameAsync(request.UserName) ?? await users.FindByEmailAsync(request.UserName);
            if (user?.Email == null)
                return Result.Ok();

            var token = await users.GeneratePasswordResetTokenAsync(user);
            var link = $"{options.PasswordResetUrl}?user={Uri.EscapeDataString(user.UserName!)}&token={Uri.EscapeDataString(token)}";
            outbox.Add(OutboxTypes.Email, new EmailMessage(user.Email, "Reset your password",
                $"Use this link to choose a new password: {link}\nIf you did not ask for this, ignore this email."));
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
        {
            var user = await users.FindByNameAsync(request.UserName);
            if (user == null)
                return Result.Invalid("Invalid or expired reset token.");

            var reset = await users.ResetPasswordAsync(user, request.Token, request.Password);
            if (!reset.Succeeded)
                return Result.Invalid(string.Join(" ", reset.Errors.Select(e => e.Description)));

            await users.ResetAccessFailedCountAsync(user);
            await RevokeAllAsync(user.Id, clock.GetUtcNow(), ct);
            return Result.Ok();
        }

        #region Tokens
        private async Task<TokenResponse> IssueAsync(AppUser user, string? ip, CancellationToken ct, RefreshToken? replacing = null)
        {
            var now = clock.GetUtcNow();
            var info = await ToDtoAsync(user);

            var claims = new List<Claim>
            {
                new(AppClaimTypes.Subject, user.Id),
                new(AppClaimTypes.Name, user.UserName!),
                new("jti", Guid.NewGuid().ToString("N")),
            };
            if (user.Email != null) claims.Add(new Claim("email", user.Email));
            if (user.DisplayName != null) claims.Add(new Claim("display_name", user.DisplayName));
            claims.AddRange(info.Roles.Select(r => new Claim(AppClaimTypes.Role, r)));
            if (user.StudentId is int s) claims.Add(new Claim(AppClaimTypes.StudentId, s.ToString()));
            if (user.InstructorId is int i) claims.Add(new Claim(AppClaimTypes.InstructorId, i.ToString()));

            var accessExpires = now.AddMinutes(options.AccessTokenMinutes);
            var accessToken = tokens.Create(claims, accessExpires);

            var refreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var refreshExpires = now.AddDays(options.RefreshTokenDays);
            var hash = Hash(refreshToken);
            db.RefreshTokens.Add(new RefreshToken
            {
                UserId = user.Id,
                TokenHash = hash,
                CreatedAt = now,
                ExpiresAt = refreshExpires,
                CreatedByIp = ip
            });
            if (replacing != null)
            {
                replacing.RevokedAt = now;
                replacing.ReplacedByHash = hash;
            }

            // Housekeeping: forget this user's tokens that expired more than a week ago.
            var cutoff = now.AddDays(-7);
            await db.RefreshTokens.Where(t => t.UserId == user.Id && t.ExpiresAt < cutoff).ExecuteDeleteAsync(ct);
            await db.SaveChangesAsync(ct);

            return new TokenResponse(accessToken, accessExpires, refreshToken, refreshExpires, info);
        }

        private async Task RevokeAllAsync(string userId, DateTimeOffset now, CancellationToken ct) =>
            await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.RevokedAt, now), ct);

        internal static string Hash(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        #endregion

        private async Task<UserInfoDto> ToDtoAsync(AppUser user) =>
            new(user.Id, user.UserName!, user.DisplayName, user.Email, (await users.GetRolesAsync(user)).Order().ToList(),
                user.StudentId, user.InstructorId);

        private static Result<UserInfoDto> Fail(IdentityResult result)
        {
            var message = string.Join(" ", result.Errors.Select(e => e.Description));
            return result.Errors.Any(e => e.Code.StartsWith("Duplicate", StringComparison.Ordinal))
                ? Result<UserInfoDto>.Conflict(message)
                : Result<UserInfoDto>.Invalid(message);
        }
    }
}
