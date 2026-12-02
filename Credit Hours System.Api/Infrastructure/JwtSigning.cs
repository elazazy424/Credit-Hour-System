using CHS.BLL.Services;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;

namespace CHS.Api.Infrastructure
{
    public sealed class JwtKey
    {
        /// <summary>Key id written in the token header ("kid"), so the right key is used to validate it.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Base64 HMAC-SHA256 key, at least 32 bytes. Keep it in user secrets, environment variables or Key Vault.</summary>
        public string Key { get; set; } = string.Empty;
    }

    public sealed class JwtOptions
    {
        public string Issuer { get; set; } = "chs-api";
        public string Audience { get; set; } = "chs-clients";

        /// <summary>
        /// Signing keys. New tokens are signed with the FIRST key; tokens signed with any listed key are accepted.
        /// To rotate: put a new key first, keep the old one second until the longest access token has expired, then remove it.
        /// </summary>
        public List<JwtKey> SigningKeys { get; set; } = new();
    }

    /// <summary>Holds the signing keys resolved at startup (with a throwaway key in Development when none is configured).</summary>
    public sealed class JwtKeyRing
    {
        public JwtKeyRing(JwtOptions options, IHostEnvironment environment, ILogger logger)
        {
            Options = options;
            var keys = options.SigningKeys.Where(k => !string.IsNullOrWhiteSpace(k.Key)).ToList();

            if (keys.Count == 0)
            {
                if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
                    throw new InvalidOperationException(
                        "No JWT signing key is configured. Set Jwt:SigningKeys:0:Id and Jwt:SigningKeys:0:Key (base64, 32+ bytes) " +
                        "in environment variables or Key Vault.");

                logger.LogWarning("No JWT signing key configured; using a temporary key. Tokens stop working when the app restarts.");
                keys.Add(new JwtKey { Id = "dev-" + Guid.NewGuid().ToString("N")[..8], Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) });
            }

            SecurityKeys = keys.Select(k =>
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(k.Key); }
                catch (FormatException) { throw new InvalidOperationException($"JWT key '{k.Id}' is not valid base64."); }
                if (bytes.Length < 32)
                    throw new InvalidOperationException($"JWT key '{k.Id}' must be at least 32 bytes.");
                return (SecurityKey)new SymmetricSecurityKey(bytes) { KeyId = k.Id };
            }).ToList();
        }

        public JwtOptions Options { get; }
        public IReadOnlyList<SecurityKey> SecurityKeys { get; }
        public SecurityKey ActiveKey => SecurityKeys[0];
    }

    public sealed class JwtAccessTokenFactory : IAccessTokenFactory
    {
        private readonly JwtKeyRing keys;
        private readonly TimeProvider clock;

        public JwtAccessTokenFactory(JwtKeyRing keys, TimeProvider clock)
        {
            this.keys = keys;
            this.clock = clock;
        }

        public string Create(IEnumerable<Claim> claims, DateTimeOffset expiresAt)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = keys.Options.Issuer,
                Audience = keys.Options.Audience,
                Subject = new ClaimsIdentity(claims),
                IssuedAt = now,
                NotBefore = now,
                Expires = expiresAt.UtcDateTime,
                SigningCredentials = new SigningCredentials(keys.ActiveKey, SecurityAlgorithms.HmacSha256)
            });
        }
    }
}
