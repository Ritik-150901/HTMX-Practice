# ProductApp — ASP.NET Core MVC + EF Core (SQL Server) + JWT + htmx 4.0

A minimal, runnable example: Razor views do CRUD on a `Product` entity
without a page reload, using htmx. Authentication uses a proper
**access token + refresh token** pair, both JWT-adjacent but living in
HttpOnly cookies rather than `localStorage`, since this is a
server-rendered app, not a JS-driven API client.

## Project layout

```
Models/Product.cs                  EF Core entity
Models/RefreshToken.cs             stored refresh tokens (see below)
Models/LoginViewModel.cs
Data/AppDbContext.cs               DbContext + seed data
Services/TokenService.cs           creates access tokens (JWT) and refresh token values
Middleware/RefreshAccessTokenMiddleware.cs   silently refreshes an expired access token
Controllers/AccountController.cs   login, explicit refresh endpoint, logout
Controllers/ProductsController.cs  [Authorize]-protected CRUD, returns partials
Views/...                          (unchanged from the htmx CRUD walkthrough)
Program.cs                         wires all of the above together
```

## Where the access token and refresh token actually are

This confused things last time because the first version only had an
access token. Here's the full picture now:

**Access token** — a real, signed JWT. Created by
`TokenService.CreateAccessToken()`. It's **not stored anywhere** on the
server; it's stateless, like any JWT — the server can validate it just by
checking the signature. It lives in the `access_token` cookie and expires
after `Jwt:AccessTokenMinutes` (default **15 minutes**, see
`appsettings.json`). This is what `[Authorize]` on `ProductsController`
actually checks.

**Refresh token** — *not* a JWT. It's just a long random string
(`TokenService.CreateRefreshTokenValue()`), meaningless on its own. It
only works because it's **looked up in the database** — the
`RefreshTokens` table (`Models/RefreshToken.cs`, added to `AppDbContext`).
It lives in the `refresh_token` cookie and lasts `Jwt:RefreshTokenDays`
(default **7 days**). Because it's stored server-side, it can be revoked
(logout, or if you build an admin "sign out everywhere" feature) in a way
a stateless JWT cannot.

Why two tokens instead of one long-lived JWT? A JWT can't be revoked
before it expires — once issued, it's valid until its `exp` claim says
otherwise, no matter what happens server-side. Keeping the JWT (access
token) short-lived limits how long a leaked one is dangerous, while the
refresh token — which *can* be revoked — is what actually controls
whether the session continues.

## Where it gets refreshed

Two places, both in the files above:

1. **Silently, automatically** — `Middleware/RefreshAccessTokenMiddleware.cs`,
   registered in `Program.cs` with `app.UseMiddleware<RefreshAccessTokenMiddleware>()`
   right before `app.UseAuthentication()`. On *every* request it checks: is
   `access_token` missing or expired? If so, and if `refresh_token` is
   present and still active in the `RefreshTokens` table, it mints a new
   access token + a new refresh token right there, before the request even
   reaches `[Authorize]`. This is why you never see an explicit "session
   expired, click to continue" — a user browsing the product list just
   keeps working past the 15-minute mark without noticing.

   One subtlety: setting a cookie (`Response.Cookies.Append`) only takes
   effect on the browser's *next* request — it can't retroactively change
   the cookie the *current* request already arrived with. So the
   middleware also stashes the fresh token in `context.Items["fresh_access_token"]`,
   and the JWT bearer handler's `OnMessageReceived` (in `Program.cs`) checks
   that first, before falling back to the cookie. That's how the same
   request that triggered the refresh still gets authenticated.

2. **Explicitly** — `POST /Account/Refresh` in `AccountController`. You
   don't need this for normal browsing (the middleware already covers
   it), but it's there if you want to refresh proactively — e.g. from a
   `setInterval` ping, or an htmx response interceptor reacting to a 401.
   It does the same rotation the middleware does, just on demand.

**Rotation, every time:** both paths *replace* the refresh token on every
use — the old row's `RevokedAt` is set, `ReplacedByToken` points at the
new value, and a fresh row is inserted. A refresh token is single-use.
If someone ever tries to reuse an already-rotated one (e.g. it was stolen
and both the attacker and the real user try it), `IsActive` is `false`
the second time and the refresh is rejected — that's your signal
something's wrong, and a real app would revoke the whole token family
here, not just the one row.

**Where it stops refreshing:** if the refresh token is missing, expired,
or revoked, the middleware does nothing, `[Authorize]` fails validation
on the (missing/expired) access token, and `OnChallenge` in `Program.cs`
redirects the browser to `/Account/Login`. That's the only path back to
a login screen — everything else happens invisibly.

```
Request comes in
      │
      ▼
RefreshAccessTokenMiddleware
      │
      ├─ access_token valid?  ──yes──▶ do nothing, continue
      │
      no
      │
      ├─ refresh_token present & active in DB?
      │        │
      │       yes ──▶ mint new access + refresh token,
      │               rotate DB row, set both cookies,
      │               stash new access token for this request
      │        │
      │       no  ──▶ do nothing
      ▼
UseAuthentication() validates the (possibly just-refreshed) access token
      │
      ├─ valid   ──▶ request proceeds to [Authorize] controller action
      └─ invalid ──▶ OnChallenge redirects to /Account/Login
```

## SQL Server setup

The connection string in `appsettings.json` targets **LocalDB**, which
ships with Visual Studio on Windows:

```
Server=(localdb)\mssqllocaldb;Database=ProductAppDb;Trusted_Connection=True;TrustServerCertificate=True;
```

If you're not on Windows, or don't have LocalDB, run SQL Server in Docker
instead and swap the connection string:

```bash
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=YourStrong!Passw0rd" \
  -p 1433:1433 --name sql1 -d mcr.microsoft.com/mssql/server:2022-latest
```

```json
"Default": "Server=localhost,1433;Database=ProductAppDb;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True;"
```

The app creates `ProductAppDb` and both tables (`Products`,
`RefreshTokens`) automatically on first run via `EnsureCreated()` — no
`dotnet ef database update` needed for this demo. Switch to real EF Core
migrations before this goes anywhere beyond local testing.

## Running it

```bash
dotnet restore
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "your-long-random-secret-here"
dotnet run
```

Go to `/Account/Login`. Demo credentials: `admin` / `password123` (see
warnings below).

## Things to change before this is real

- **Login credential check** is hardcoded. Replace with ASP.NET Core
  Identity or a real user store with hashed passwords.
- **JWT key** must come from a secret store (user-secrets locally, Key
  Vault / environment variables in production) — never commit a real one.
- **Refresh token reuse detection** currently just rejects the reused
  token; a production system should also revoke the entire token family
  (walk `ReplacedByToken` back) and force re-login, since reuse is a
  strong signal of theft.
- `Secure = true` on both cookies means they won't be sent over plain
  HTTP — run this over `https` (the `dotnet run` dev cert is fine) or set
  it to `false` only for local HTTP testing.
- Nothing here purges expired/revoked rows from `RefreshTokens` — add a
  cleanup job for a real deployment.
