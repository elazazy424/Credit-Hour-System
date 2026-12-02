using CHS.BLL.Interfaces;
using CHS.DAL.Entites.Identity;
using Credit_Hours_System.Api.Dtos;
using Credit_Hours_System.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Credit_Hours_System.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    public class AccountController : ControllerBase
    {
        private const string ForgetPasswordResponse = "If the account exists, a password reset link has been sent to its email address.";

        private readonly UserManager<AppUser> userManager;
        private readonly SignInManager<AppUser> signInManager;
        private readonly ITokenService tokenService;
        private readonly IEmailSender emailSender;
        private readonly IConfiguration configuration;

        public AccountController(
            UserManager<AppUser> userManager,
            SignInManager<AppUser> signInManager,
            ITokenService tokenService,
            IEmailSender emailSender,
            IConfiguration configuration)
        {
            this.userManager = userManager;
            this.signInManager = signInManager;
            this.tokenService = tokenService;
            this.emailSender = emailSender;
            this.configuration = configuration;
        }

        #region register
        /// <summary>
        /// Creates a login account. The account has no role and no access until an admin links it
        /// to a student or instructor with POST api/Roles/assign.
        /// </summary>
        [HttpPost("register")]
        public async Task<ActionResult<UserDto>> Register(RegisterDto registerDto)
        {
            if (await userManager.FindByEmailAsync(registerDto.Email) != null)
            {
                return Problem("Email already exists.", statusCode: StatusCodes.Status409Conflict);
            }

            var user = new AppUser
            {
                Email = registerDto.Email,
                UserName = registerDto.UserName,
                DisplayName = registerDto.DisplayName,
            };

            var result = await userManager.CreateAsync(user, registerDto.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(error.Code, error.Description);
                return ValidationProblem(ModelState);
            }

            return Ok(new UserDto
            {
                Id = user.Id,
                UserName = user.UserName,
                DisplayName = user.DisplayName,
                Token = await tokenService.CreateToken(user, userManager)
            });
        }
        #endregion

        #region check if email exists or not
        [HttpGet("emailExists")]
        public async Task<ActionResult<bool>> CheckEmailExistsAsync([FromQuery] string email)
        {
            return await userManager.FindByEmailAsync(email) != null;
        }
        #endregion

        #region Login
        [HttpPost("login")]
        public async Task<ActionResult<UserDto>> Login(loginDto loginDto)
        {
            var user = await userManager.FindByNameAsync(loginDto.Username);
            if (user is null)
            {
                return Problem("Invalid username or password.", statusCode: StatusCodes.Status401Unauthorized);
            }

            var result = await signInManager.CheckPasswordSignInAsync(user, loginDto.Password, lockoutOnFailure: true);
            if (result.IsLockedOut)
            {
                return Problem("Account is temporarily locked after too many failed attempts. Try again later.", statusCode: StatusCodes.Status423Locked);
            }
            if (!result.Succeeded)
            {
                return Problem("Invalid username or password.", statusCode: StatusCodes.Status401Unauthorized);
            }

            return Ok(new UserDto
            {
                UserName = user.UserName,
                DisplayName = user.DisplayName,
                InstructorType = user.InstructorType,
                Id = user.Id,
                StudentId = user.StudentId,
                InstructorId = user.InstructorId,
                Roles = await userManager.GetRolesAsync(user),
                Token = await tokenService.CreateToken(user, userManager)
            });
        }
        #endregion

        #region reset password
        [HttpPost("resetPassword")]
        public async Task<ActionResult> ResetPassword(ResetPasswordDto resetPasswordDto)
        {
            var user = await userManager.FindByNameAsync(resetPasswordDto.UserName);
            if (user is null)
            {
                return Problem("Invalid or expired reset token.", statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await userManager.ResetPasswordAsync(user, resetPasswordDto.Token, resetPasswordDto.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(error.Code, error.Description);
                return ValidationProblem(ModelState);
            }

            return Ok("Password has been reset.");
        }
        #endregion

        #region forget password
        /// <summary>
        /// Emails a password-reset link to the account's address. The response is the same whether
        /// or not the account exists, and the reset token is never returned to the caller.
        /// </summary>
        [HttpPost("forgetPassword")]
        public async Task<ActionResult> ForgetPassword(ForgetPasswordDto forgetPasswordDto, CancellationToken cancellationToken)
        {
            var user = await userManager.FindByNameAsync(forgetPasswordDto.UserName);
            if (user is null || string.IsNullOrEmpty(user.Email))
            {
                return Ok(ForgetPasswordResponse);
            }

            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var resetLink = BuildResetLink(token, user.UserName!);

            await emailSender.SendAsync(
                user.Email,
                "Reset your Credit Hours System password",
                $"Use this link to reset your password: {resetLink}\n\nIf you did not ask for this, ignore this email.",
                cancellationToken);

            return Ok(ForgetPasswordResponse);
        }

        private string BuildResetLink(string token, string userName)
        {
            var baseUrl = configuration["App:PasswordResetUrl"];
            var query = $"token={Uri.EscapeDataString(token)}&username={Uri.EscapeDataString(userName)}";
            if (!string.IsNullOrWhiteSpace(baseUrl))
            {
                var separator = baseUrl.Contains('?') ? "&" : "?";
                return baseUrl + separator + query;
            }
            return $"{Request.Scheme}://{Request.Host}/reset-password?{query}";
        }
        #endregion

        #region signout
        /// <summary>
        /// JWTs are stateless, so the client signs out by discarding its token.
        /// This endpoint is kept for compatibility.
        /// </summary>
        [Authorize]
        [HttpPost("signout")]
        public new async Task<ActionResult> SignOut()
        {
            await signInManager.SignOutAsync();
            return Ok();
        }
        #endregion

        #region Get the Id of the current user
        [Authorize]
        [HttpGet("currentUserId")]
        public ActionResult<string> GetCurrentUserId()
        {
            var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return id is null ? Problem("NameIdentifier claim not found.", statusCode: StatusCodes.Status400BadRequest) : Ok(id);
        }
        #endregion
    }
}
