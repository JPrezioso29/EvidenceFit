using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Api.Local;

// The installed app's "local mode" (ADR-020). The same API runs inside the desktop app, listening only on
// 127.0.0.1 at a random port, with three differences from the website:
//   1. Storage is a file on the device (Infrastructure/Stores/Local), not MongoDB.
//   2. There are no accounts. The person at the computer owns every profile (LocalOwner.Id).
//   3. Instead of a sign-in cookie, every launch creates a random secret. The app's window receives it once in
//      its first URL and keeps it in a cookie; any other program on the computer, or a web page trying to reach
//      127.0.0.1, does not have it and gets 401 on every /api call.

/// <summary>Which kind of host the API is running in.</summary>
public enum AppMode
{
    /// <summary>The website: MongoDB, accounts, the developer's evidence workbench.</summary>
    Server,

    /// <summary>The installed app: on-device data, no accounts, read-only evidence.</summary>
    Local,
}

/// <summary>A controller that exists only on the website (accounts, the developer page).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ServerOnlyAttribute : Attribute;

/// <summary>A controller that exists only in the installed app.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LocalOnlyAttribute : Attribute;

/// <summary>Removes the controllers that do not belong to the current mode, so their routes do not exist at all.</summary>
public sealed class ModeControllerFilter(AppMode mode) : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        var excluded = mode == AppMode.Local ? typeof(ServerOnlyAttribute) : typeof(LocalOnlyAttribute);
        foreach (var c in feature.Controllers.Where(c => c.GetCustomAttribute(excluded) is not null).ToList())
            feature.Controllers.Remove(c);
    }
}

public sealed class LaunchOptions
{
    /// <summary>Random per launch, set by the desktop host. Never written to disk or logs.</summary>
    public string Token { get; set; } = "";

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
}

/// <summary>Signs in every request that carries this launch's secret as the device's owner.</summary>
public sealed class LaunchTokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IOptions<LaunchOptions> launch)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Launch";
    public const string CookieName = "EvidenceFit.Launch";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(CookieName, out var presented) || !Matches(presented, launch.Value.Token))
            return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, LocalOwner.Id)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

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

public static class LocalModeSetup
{
    public static IServiceCollection AddEvidenceFitLocalAuth(this IServiceCollection services)
    {
        services.AddAuthentication(LaunchTokenHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, LaunchTokenHandler>(LaunchTokenHandler.SchemeName, null);
        services.AddAuthorization(o =>
            o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    /// <summary>
    /// Runs first. Rejects requests whose Host is not 127.0.0.1 (a defence against DNS rebinding: a web page that
    /// points its own domain at 127.0.0.1 still sends its own host name), and turns the one-time
    /// <c>?launch=secret</c> in the window's first URL into a cookie, then reloads without it.
    /// </summary>
    public static IApplicationBuilder UseLaunchToken(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Host.Host is not ("127.0.0.1" or "localhost"))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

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
