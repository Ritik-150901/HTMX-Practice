using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ProductApp.Data;
using ProductApp.Middleware;
using ProductApp.Services;

var builder = WebApplication.CreateBuilder(args);

// --- MVC + EF Core -----------------------------------------------------
builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured")));

builder.Services.AddScoped<TokenService>();

// --- Antiforgery: allow the token to arrive as a header (used by the
//     htmx DELETE requests, which have no form body to read it from) ---
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

// --- JWT auth, token read from an HttpOnly cookie instead of the
//     Authorization header, since this is a browser/htmx app, not an API
//     client that would attach "Authorization: Bearer ..." itself. -------
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is not configured");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // RefreshAccessTokenMiddleware (registered below, runs earlier
                // in the pipeline) may have already minted a brand-new access
                // token for THIS request — its Set-Cookie header only takes
                // effect on the *next* request, so check its stashed value
                // first, then fall back to whatever cookie came in.
                if (context.HttpContext.Items.TryGetValue("fresh_access_token", out var fresh)
                    && fresh is string freshToken)
                {
                    context.Token = freshToken;
                }
                else if (context.Request.Cookies.TryGetValue("access_token", out var token))
                {
                    context.Token = token;
                }
                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                // Reached only if there's no usable access token AND no valid
                // refresh token (RefreshAccessTokenMiddleware already tried).
                // Send the browser to the login page instead of a bare 401.
                context.HandleResponse();
                context.Response.Redirect("/Account/Login");
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// --- Dev-only: auto-create the SQL Server DB and seed data ---------------
// EnsureCreated() is fine for this demo so you don't need the `dotnet-ef`
// tool, and it will create the ProductAppDb database itself if it doesn't
// exist yet. For a real app, switch to migrations: `dotnet ef migrations
// add Init` then `db.Database.Migrate()` here instead.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// Must run before UseAuthentication() — see RefreshAccessTokenMiddleware
// for why (it silently mints a fresh access token here when needed).
app.UseMiddleware<RefreshAccessTokenMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

// Needed alongside the conventional route above so the attribute-routed
// actions in ProductsController (e.g. "Products/{id:int}") are matched too.
app.MapControllers();

app.Run();

