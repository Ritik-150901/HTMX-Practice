using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ProductApp.Services
{
    public class TokenService
    {
        private readonly IConfiguration _config;

        public int AccessTokenMinutes { get; }
        public int RefreshTokenDays { get; }

        public TokenService(IConfiguration config)
        {
            _config = config;
            AccessTokenMinutes = _config.GetValue<int?>("Jwt:AccessTokenMinutes") ?? 15;
            RefreshTokenDays = _config.GetValue<int?>("Jwt:RefreshTokenDays") ?? 7;
        }

        // The access token: a real, signed JWT. Short-lived on purpose —
        // if it leaks, the damage window is small.
        public (string Token, DateTime ExpiresAtUtc) CreateAccessToken(string username)
        {
            var expires = DateTime.UtcNow.AddMinutes(AccessTokenMinutes);

            var claims = new[]
            {
                new Claim(ClaimTypes.Name, username),
                new Claim(JwtRegisteredClaimNames.Sub, username),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: expires,
                signingCredentials: creds);

            return (new JwtSecurityTokenHandler().WriteToken(token), expires);
        }

        // The refresh token: NOT a JWT — just a random opaque value. It only
        // means anything because we look it up against the RefreshTokens
        // table; it can't be inspected or forged like a JWT could.
        public string CreateRefreshTokenValue()
        {
            var bytes = RandomNumberGenerator.GetBytes(64);
            return Convert.ToBase64String(bytes);
        }

        // Cheap expiry check on a JWT string without re-validating its
        // signature — used by the refresh middleware to decide "is the
        // access token stale enough that we should try to refresh it?"
        public bool IsExpired(string jwt)
        {
            try
            {
                var token = new JwtSecurityTokenHandler().ReadJwtToken(jwt);
                return token.ValidTo <= DateTime.UtcNow;
            }
            catch
            {
                return true; // unparseable -> treat as expired
            }
        }
    }
}
