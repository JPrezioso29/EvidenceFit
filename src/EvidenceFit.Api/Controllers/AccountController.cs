using System.ComponentModel.DataAnnotations;
using EvidenceFit.Api.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.RateLimiting;

namespace EvidenceFit.Api.Controllers;

public sealed class CredentialsInput
{
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, StringLength(200)] public string Password { get; set; } = "";
    /// <summary>Keep the session after the browser closes (up to 14 days, renewed while in use).</summary>
    public bool RememberMe { get; set; } = true;
}

public sealed class ChangePasswordInput
{
    [Required, StringLength(200)] public string CurrentPassword { get; set; } = "";
    [Required, StringLength(200)] public string NewPassword { get; set; } = "";
}

public sealed class DeleteAccountInput
{
    /// <summary>Asked again so that an unattended, signed-in browser cannot be used to delete the account.</summary>
    [Required, StringLength(200)] public string Password { get; set; } = "";
}

/// <summary>Who is signed in. <c>IsLocal</c> is true in the installed app, which has no accounts (ADR-020).</summary>
public sealed record AccountView(string Id, string Email, bool IsAdmin, bool IsLocal = false);

/// <summary>The full export: the account (no password hash or security fields) and every profile's data.</summary>
public sealed record AccountExport(DateTime ExportedAtUtc, string Email, DateTime AccountCreatedAtUtc, IReadOnlyList<ProfileData> Profiles);

/// <summary>
/// Create an account, sign in and out, and change the password. Passwords are hashed by Identity and never
/// logged or returned. Error messages for sign-in are deliberately the same for "no such account" and
/// "wrong password", so the endpoint cannot be used to discover who has an account.
/// </summary>
[ApiController]
[Route("api/account")]
[Local.ServerOnly] // the installed app has no accounts; Local/LocalAccountController.cs takes this route there
public sealed class AccountController(UserManager<AppUser> users, SignInManager<AppUser> signIn, AdminRoleSync adminRoles,
    IProfileStore profiles, IPersonalDataStore personalData, ILogger<AccountController> log) : ControllerBase
{
    private const string BadCredentials = "Email or password is incorrect.";

    // Used to spend the same time hashing when the email is unknown as when the password is wrong, so response
    // timing does not reveal whether an account exists.
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString()));

    /// <summary>The signed-in account, or 204 when nobody is signed in. The client calls this on start-up.</summary>
    [HttpGet("me")]
    [AllowAnonymous]
    public async Task<ActionResult<AccountView>> Me()
    {
        var user = await users.GetUserAsync(User);
        return user is null ? NoContent() : View(user);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthRateLimitPolicy)]
    public async Task<ActionResult<AccountView>> Register(CredentialsInput input)
    {
        var email = input.Email.Trim();
        var user = new AppUser { UserName = email, Email = email };
        var result = await users.CreateAsync(user, input.Password);
        if (!result.Succeeded)
        {
            // Duplicate-account errors get one neutral message; password-rule errors are shown as they are.
            var duplicate = result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
            return ValidationProblem(duplicate
                ? "Could not create an account with that email. If you already have one, sign in instead."
                : string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        await adminRoles.SyncAsync(user);
        await signIn.SignInAsync(user, input.RememberMe);
        return View(user);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthRateLimitPolicy)]
    public async Task<ActionResult<AccountView>> Login(CredentialsInput input)
    {
        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyHash.Value, input.Password);
            return Problem(title: BadCredentials, statusCode: StatusCodes.Status401Unauthorized);
        }

        var check = await signIn.CheckPasswordSignInAsync(user, input.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
            return Problem(title: "Too many wrong passwords", detail: "This account is locked for 15 minutes. Try again later.",
                statusCode: StatusCodes.Status429TooManyRequests);
        if (!check.Succeeded)
            return Problem(title: BadCredentials, statusCode: StatusCodes.Status401Unauthorized);

        // Roles are written into the cookie at sign-in, so sync them first.
        await adminRoles.SyncAsync(user);
        await signIn.SignInAsync(user, input.RememberMe);
        return View(user);
    }

    [HttpPost("logout")]
    [AllowAnonymous] // signing out when already signed out is harmless
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return NoContent();
    }

    /// <summary>Changes the password. Other sessions of this account are signed out within 5 minutes; this one stays signed in.</summary>
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordInput input)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded)
            return ValidationProblem(string.Join(" ", result.Errors.Select(e => e.Code == "PasswordMismatch" ? "The current password is incorrect." : e.Description)));
        await signIn.RefreshSignInAsync(user);
        return NoContent();
    }

    /// <summary>
    /// Downloads everything stored about the signed-in account as one JSON file: every profile with its plans,
    /// workouts, bodyweight, change requests and source rules. Readable by people and other programs.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var data = new List<ProfileData>();
        foreach (var p in await profiles.ListForOwnerAsync(user.Id, ct))
            if (await personalData.ExportProfileAsync(p.Id, ct) is { } d) data.Add(d);

        var export = new AccountExport(DateTime.UtcNow, user.Email, user.CreatedAtUtc, data);
        var json = JsonSerializer.SerializeToUtf8Bytes(export, HttpContext.RequestServices
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<JsonOptions>>().Value.JsonSerializerOptions);
        return File(json, "application/json", $"evidencefit-export-{DateTime.UtcNow:yyyy-MM-dd}.json");
    }

    /// <summary>
    /// Permanently deletes the account and all of its profiles' data, then signs out. Needs the password.
    /// Other signed-in browsers lose access within 5 minutes (their session no longer matches an account).
    /// </summary>
    [HttpPost("delete")]
    [EnableRateLimiting(AuthSetup.AuthRateLimitPolicy)]
    public async Task<IActionResult> Delete(DeleteAccountInput input, CancellationToken ct)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        if (!await users.CheckPasswordAsync(user, input.Password))
            return Problem(title: "The password is incorrect.", statusCode: StatusCodes.Status400BadRequest);

        // Personal data first, the account last: if anything fails, the account still exists to retry with.
        foreach (var p in await profiles.ListForOwnerAsync(user.Id, ct))
            await personalData.DeleteProfileAsync(p.Id, ct);
        var result = await users.DeleteAsync(user);
        if (!result.Succeeded) return Problem(title: "The account could not be deleted. Try again.", statusCode: StatusCodes.Status500InternalServerError);

        await signIn.SignOutAsync();
        log.LogInformation("Account {AccountId} deleted by its owner", user.Id); // the id only: no personal data in logs
        return NoContent();
    }

    private AccountView View(AppUser user) => new(user.Id, user.Email, user.Roles.Contains(AppRoles.Admin));
}
