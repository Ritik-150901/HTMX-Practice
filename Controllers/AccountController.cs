using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductApp.Data;
using ProductApp.Models;
using ProductApp.Services;

namespace ProductApp.Controllers
{
    public class AccountController : Controller
    {
        private const string AccessCookie = "access_token";
        private const string RefreshCookie = "refresh_token";

        private readonly AppDbContext _db;
        private readonly TokenService _tokens;

        public AccountController(AppDbContext db, TokenService tokens)
        {
            _db = db;
            _tokens = tokens;
        }

        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Products");

            return View(new LoginViewModel());
        }

        // NOTE: Demo-only credential check. Replace with ASP.NET Core Identity
        // or a real user store + hashed passwords before shipping this anywhere.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            if (model.Username != "admin" || model.Password != "password123")
            {
                model.Error = "Invalid username or password.";
                return View(model);
            }

            await IssueTokenPairAsync(model.Username);

            return RedirectToAction("Index", "Products");
        }

        // POST /Account/Refresh — an explicit way to refresh, callable from
        // htmx (e.g. hx-post="/Account/Refresh" on an "HX-Response: 401"
        // handler). In normal use you won't need to call this yourself:
        // RefreshAccessTokenMiddleware already does it silently on any
        // request where the access token has expired. This endpoint exists
        // for cases like a long-idle browser tab where you'd rather refresh
        // proactively than wait for the next navigation.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Refresh()
        {
            var refreshTokenValue = Request.Cookies[RefreshCookie];
            if (string.IsNullOrEmpty(refreshTokenValue))
                return Unauthorized();

            var stored = await _db.RefreshTokens
                .SingleOrDefaultAsync(rt => rt.Token == refreshTokenValue);

            if (stored is null || !stored.IsActive)
                return Unauthorized();

            await IssueTokenPairAsync(stored.Username, rotatedFrom: stored);

            return Ok();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var refreshTokenValue = Request.Cookies[RefreshCookie];
            if (!string.IsNullOrEmpty(refreshTokenValue))
            {
                var stored = await _db.RefreshTokens
                    .SingleOrDefaultAsync(rt => rt.Token == refreshTokenValue);
                if (stored is not null)
                {
                    stored.RevokedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync();
                }
            }

            Response.Cookies.Delete(AccessCookie);
            Response.Cookies.Delete(RefreshCookie);
            return RedirectToAction("Login");
        }

        private async Task IssueTokenPairAsync(string username, RefreshToken? rotatedFrom = null)
        {
            var (accessToken, accessExpires) = _tokens.CreateAccessToken(username);
            var refreshTokenValue = _tokens.CreateRefreshTokenValue();

            if (rotatedFrom is not null)
            {
                rotatedFrom.RevokedAt = DateTime.UtcNow;
                rotatedFrom.ReplacedByToken = refreshTokenValue;
            }

            _db.RefreshTokens.Add(new RefreshToken
            {
                Token = refreshTokenValue,
                Username = username,
                ExpiresAt = DateTime.UtcNow.AddDays(_tokens.RefreshTokenDays)
            });
            await _db.SaveChangesAsync();

            Response.Cookies.Append(AccessCookie, accessToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = accessExpires
            });

            Response.Cookies.Append(RefreshCookie, refreshTokenValue, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTimeOffset.UtcNow.AddDays(_tokens.RefreshTokenDays)
            });
        }
    }
}
