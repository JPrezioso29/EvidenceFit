using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Api.Identity;

/// <summary>
/// Everything about signing in, in one place. Read with docs/DECISIONS.md, ADR-011.
///
/// - Accounts: ASP.NET Core Identity (password hashing, lockout, security stamps) with a MongoDB store.
/// - Sessions: an encrypted, HttpOnly, SameSite=Strict cookie. JavaScript cannot read it, and browsers do not
///   send it on requests that start from other sites, which blocks cross-site request forgery.
/// - Default deny: every endpoint requires a signed-in account unless it is explicitly marked [AllowAnonymous].
/// - Rate limits on the sign-in endpoints, on top of Identity's per-account lockout.
/// </summary>
public static class AuthSetup
{
    public const string AuthRateLimitPolicy = "auth";

    public static IServiceCollection AddEvidenceFitAuth(this IServiceCollection services, IHostEnvironment env)
    {

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();

        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;

                // Length over composition rules, following NIST SP 800-63B: long passphrases are both easier to
                // remember and harder to guess than short passwords with forced symbols.
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 4;

                // 5 wrong passwords lock the account for 15 minutes (slows password guessing per account).
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                o.SignIn.RequireConfirmedEmail = false; // no email service; see AppUser.EmailConfirmed
            })
            .AddSignInManager()
            .AddUserStore<MongoUserStore>()
            .AddClaimsPrincipalFactory<RoleClaimsPrincipalFactory>();

        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "EvidenceFit.Auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            // Development runs on plain http://localhost; everywhere else the cookie is only sent over HTTPS.
            o.Cookie.SecurePolicy = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromDays(14);
            o.SlidingExpiration = true;

            // This is an API: answer 401/403 instead of redirecting to a login page that does not exist.
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        });

        // How often a signed-in session re-checks the account's security stamp. After a password change, other
        // sessions are signed out within this time.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

        services.AddAuthorization(o =>
        {
            // Default deny: an endpoint with no [Authorize]/[AllowAnonymous] still requires a signed-in account.
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });

        // Per client IP: at most 10 sign-in or registration attempts a minute. Lockout protects one account;
        // this slows one client trying many accounts.
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (ctx, ct) => new ValueTask(ctx.HttpContext.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many attempts",
                Detail = "Wait a minute and try again.",
            }, ct));
            o.AddPolicy(AuthRateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                // Auth:AttemptsPerMinute exists so the database tests can create many accounts quickly; keep the
                // default of 10 everywhere else. Read per request because configuration is final only then.
                _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, http.RequestServices.GetRequiredService<IConfiguration>().GetValue("Auth:AttemptsPerMinute", 10)), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        services.AddScoped<AdminRoleSync>();
        return services;
    }
}

/// <summary>
/// Puts the account's roles into the sign-in cookie so [Authorize(Roles = ...)] works. Identity's built-in
/// factory only does this when a separate role store is registered; this app keeps roles on the account
/// itself (there is only one role), so it adds them here.
/// </summary>
public sealed class RoleClaimsPrincipalFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        foreach (var role in await UserManager.GetRolesAsync(user))
            identity.AddClaim(new Claim(Options.ClaimsIdentity.RoleClaimType, role));
        return identity;
    }
}

/// <summary>
/// Configuration decides who is a developer: <c>Admin:Emails</c> lists the accounts that get the Admin role.
/// The role is synced every time someone signs in, so removing an email from the list takes the role away at
/// that account's next sign-in. There is no UI to grant admin, so a compromised admin cannot create more.
/// </summary>
public sealed class AdminRoleSync(UserManager<AppUser> users, IConfiguration config)
{
    public async Task SyncAsync(AppUser user)
    {
        var adminEmails = config.GetSection("Admin:Emails").Get<string[]>() ?? [];
        var shouldBeAdmin = adminEmails.Any(e => string.Equals(e.Trim(), user.Email, StringComparison.OrdinalIgnoreCase));
        var isAdmin = await users.IsInRoleAsync(user, AppRoles.Admin);
        if (shouldBeAdmin && !isAdmin) await users.AddToRoleAsync(user, AppRoles.Admin);
        if (!shouldBeAdmin && isAdmin) await users.RemoveFromRoleAsync(user, AppRoles.Admin);
    }
}
