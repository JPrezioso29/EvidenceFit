using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Api.Access;

// Who may call the API (ADR-020, ADR-022). There are no accounts or passwords: both hosts run only on this
// computer, and every request that gets through acts as the device's owner. The question is only "is this
// request from our own page?", answered per host:
//
//   Both:      the connection must come from this computer, and the Host header must be localhost or 127.0.0.1
//              (a web page that points its own domain at 127.0.0.1 still sends its own name: DNS rebinding).
//   Desktop:   a random secret per launch. The app's window gets it once in its first URL and keeps it in a
//              cookie; other programs and other browsers on the computer do not have it (LaunchTokenHandler).
//   Developer: the browser's own report of where a request comes from (Fetch Metadata, the Sec-Fetch-Site
//              header). Pages of the workbench itself are let in; other web sites, and other web apps on
//              localhost, are refused (DeveloperAccessHandler). Programs that are not browsers send no such
//              header and are let in: they could read MongoDB and the data folder directly anyway.
//
// Default deny: every endpoint requires a caller that passed, unless marked [AllowAnonymous].

public static class AppRoles
{
    /// <summary>The Developer page. Only the developer's workbench grants it.</summary>
    public const string Admin = "Admin";
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>The owner id profiles are stored under: <c>LocalOwner.Id</c> for every caller that got in.</summary>
    public static string? AccountId(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;
}

public sealed class LaunchOptions
{
    /// <summary>Random per launch, set by the desktop host. Never written to disk or logs.</summary>
    public string Token { get; set; } = "";

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
}

/// <summary>Desktop: lets in every request that carries this launch's secret.</summary>
public sealed class LaunchTokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IOptions<LaunchOptions> launch)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Launch";
    public const string CookieName = "EvidenceFit.Launch";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(Request.Cookies.TryGetValue(CookieName, out var presented) && Matches(presented, launch.Value.Token)
            ? AccessSetup.Owner(SchemeName)
            : AuthenticateResult.NoResult());

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    /// <summary>Constant-time comparison, so timing does not reveal how much of a guess was right.</summary>
    public static bool Matches(string? presented, string expected) =>
        !string.IsNullOrEmpty(expected) && presented is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));
}

/// <summary>Developer: lets in requests that are not from another site, as the developer, with the Developer page.</summary>
public sealed class DeveloperAccessHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Developer";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // "same-origin": the workbench's own pages. "none": an address typed or bookmarked. Absent: not a browser.
        // Refused: "cross-site" (any other web site) and "same-site" (another web app on localhost, other port).
        var site = Request.Headers["Sec-Fetch-Site"].ToString();
        return Task.FromResult(site is "" or "same-origin" or "none"
            ? AccessSetup.Owner(SchemeName, new Claim(ClaimTypes.Name, "developer"), new Claim(ClaimTypes.Role, AppRoles.Admin))
            : AuthenticateResult.NoResult());
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }
}

public static class AccessSetup
{
    public static IServiceCollection AddEvidenceFitAccess(this IServiceCollection services, AppMode mode)
    {
        if (mode == AppMode.Desktop)
            services.AddAuthentication(LaunchTokenHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, LaunchTokenHandler>(LaunchTokenHandler.SchemeName, null);
        else
            services.AddAuthentication(DeveloperAccessHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, DeveloperAccessHandler>(DeveloperAccessHandler.SchemeName, null);

        // Default deny: an endpoint with no [Authorize]/[AllowAnonymous] still requires a caller that got in.
        services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    internal static AuthenticateResult Owner(string scheme, params Claim[] extra)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, LocalOwner.Id), .. extra], scheme);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), scheme));
    }

    /// <summary>
    /// Runs first, in both hosts. Refuses connections from other computers (403) and requests addressed to any
    /// other host name (400). In-process test servers have no remote address and are allowed.
    /// </summary>
    public static IApplicationBuilder UseThisComputerOnly(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var remote = ctx.Connection.RemoteIpAddress;
        if (remote is not null && !IPAddress.IsLoopback(remote))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        if (ctx.Request.Host.Host is not ("127.0.0.1" or "localhost"))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await next();
    });

    /// <summary>
    /// Desktop: turns the one-time <c>?launch=secret</c> in the window's first URL into an HttpOnly, SameSite=Strict
    /// cookie, then reloads without it, so the secret never stays in the address.
    /// </summary>
    public static IApplicationBuilder UseLaunchToken(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Query.TryGetValue("launch", out var presented))
        {
            var token = ctx.RequestServices.GetRequiredService<IOptions<LaunchOptions>>().Value.Token;
            if (LaunchTokenHandler.Matches(presented, token))
                ctx.Response.Cookies.Append(LaunchTokenHandler.CookieName, token, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = SameSiteMode.Strict,
                    Path = "/",
                    IsEssential = true,
                });
            ctx.Response.Redirect(ctx.Request.Path); // drop the secret from the address
            return;
        }

        await next();
    });
}
