using Microsoft.EntityFrameworkCore;
using ProductApp.Data;
using ProductApp.Models;
using ProductApp.Services;

namespace ProductApp.Middleware
{
    // Runs on every request, BEFORE app.UseAuthentication(). If the access
    // token cookie is missing/expired but a valid refresh token cookie is
    // present, it mints a new access token + rotates the refresh token,
    // right here on the server — no client-side JS or extra round trip
    // needed. By the time UseAuthentication() runs, it sees a fresh token.
    public class RefreshAccessTokenMiddleware
    {
        private readonly RequestDelegate _next;
        private const string AccessCookie = "access_token";
        private const string RefreshCookie = "refresh_token";

        public RefreshAccessTokenMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, AppDbContext db, TokenService tokens)
        {
            var accessToken = context.Request.Cookies[AccessCookie];
            var refreshTokenValue = context.Request.Cookies[RefreshCookie];

            bool needsRefresh = string.IsNullOrEmpty(accessToken) || tokens.IsExpired(accessToken);

            if (needsRefresh && !string.IsNullOrEmpty(refreshTokenValue))
            {
                var stored = await db.RefreshTokens
                    .SingleOrDefaultAsync(rt => rt.Token == refreshTokenValue);

                if (stored is not null && stored.IsActive)
                {
                    // Rotate: the refresh token just used is immediately
                    // revoked and replaced. A refresh token that gets
                    // reused (e.g. it was stolen and both the attacker and
                    // the real user try to use it) will fail the second
                    // time, since IsActive is now false.
                    var (newAccessToken, _) = tokens.CreateAccessToken(stored.Username);
                    var newRefreshValue = tokens.CreateRefreshTokenValue();

                    stored.RevokedAt = DateTime.UtcNow;
                    stored.ReplacedByToken = newRefreshValue;

                    db.RefreshTokens.Add(new RefreshToken
                    {
                        Token = newRefreshValue,
                        Username = stored.Username,
                        ExpiresAt = DateTime.UtcNow.AddDays(tokens.RefreshTokenDays)
                    });
                    await db.SaveChangesAsync();

                    context.Response.Cookies.Append(AccessCookie, newAccessToken, new CookieOptions
                    {
                        HttpOnly = true,
                        Secure = true,
                        SameSite = SameSiteMode.Strict,
                        Expires = DateTimeOffset.UtcNow.AddMinutes(tokens.AccessTokenMinutes)
                    });
                    context.Response.Cookies.Append(RefreshCookie, newRefreshValue, new CookieOptions
                    {
                        HttpOnly = true,
                        Secure = true,
                        SameSite = SameSiteMode.Strict,
                        Expires = DateTimeOffset.UtcNow.AddDays(tokens.RefreshTokenDays)
                    });

                    // The Set-Cookie header above only affects FUTURE requests —
                    // it doesn't change context.Request.Cookies for the request
                    // we're already handling. Stash the new token here so the
                    // JWT bearer handler's OnMessageReceived (see Program.cs)
                    // can pick it up for this same request too.
                    context.Items["fresh_access_token"] = newAccessToken;
                }
                // else: refresh token missing/expired/revoked -> do nothing.
                // UseAuthentication() will fail to validate (no/expired
                // access token) and OnChallenge redirects to /Account/Login.
            }

            await _next(context);
        }
    }
}
