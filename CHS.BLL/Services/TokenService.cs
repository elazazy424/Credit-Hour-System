using CHS.BLL.Common;
using CHS.BLL.Interfaces;
using CHS.DAL.Entites.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace CHS.BLL.Services
{
    public class TokenService : ITokenService
    {
        private const double DefaultDurationInHours = 8;
        private readonly IConfiguration configuration;

        public TokenService(IConfiguration configuration)
        {
            this.configuration = configuration;
        }

        public async Task<string> CreateToken(AppUser user, UserManager<AppUser> userManager)
        {
            var authClaims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.UserName!),
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            if (user.StudentId.HasValue)
                authClaims.Add(new Claim(AppClaimTypes.StudentId, user.StudentId.Value.ToString(CultureInfo.InvariantCulture)));

            if (user.InstructorId.HasValue)
                authClaims.Add(new Claim(AppClaimTypes.InstructorId, user.InstructorId.Value.ToString(CultureInfo.InvariantCulture)));

            var userRoles = await userManager.GetRolesAsync(user);
            foreach (var role in userRoles)
            {
                authClaims.Add(new Claim(ClaimTypes.Role, role));
            }

            var authKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["JWT:Key"]!));
            var token = new JwtSecurityToken(
                issuer: configuration["JWT:ValidIssuer"],
                audience: configuration["JWT:ValidAudience"],
                expires: DateTime.UtcNow.AddHours(GetDurationInHours()),
                claims: authClaims,
                signingCredentials: new SigningCredentials(authKey, SecurityAlgorithms.HmacSha256Signature));

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private double GetDurationInHours()
        {
            return double.TryParse(configuration["JWT:DurationInHours"], NumberStyles.Float, CultureInfo.InvariantCulture, out var hours) && hours > 0
                ? hours
                : DefaultDurationInHours;
        }
    }
}
