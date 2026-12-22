using EvidenceFit.Api.Access;
using EvidenceFit.Infrastructure.Stores;
using EvidenceFit.App.Services;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

/// <summary>What the screens need to know about the caller. There are no accounts (ADR-022).</summary>
/// <param name="Id">The owner id profiles are stored under (always <c>LocalOwner.Id</c>).</param>
/// <param name="IsAdmin">True in the developer's workbench: shows the Developer page.</param>
/// <param name="IsDesktopApp">True in the installed app's window, which has no address bar: links open in the browser.</param>
public sealed record AccountView(string Id, bool IsAdmin, bool IsDesktopApp);

/// <summary>
/// The person's data on this device: where it is, settings, backup, and restore. The same in both hosts; there is
/// nothing to register, sign in to, or sign out of. The logic is in EvidenceFit.App/Services/DataService.cs, shared
/// with the Android app.
/// </summary>
[ApiController]
[Route("api/account")]
public sealed class AccountController(DataService data, HostMode host) : ControllerBase
{
    /// <summary>The caller, or 204 when the request did not get in (desktop: no launch secret).</summary>
    [HttpGet("me")]
    [AllowAnonymous]
    public ActionResult<AccountView> Me() =>
        User.AccountId() is { } id
            ? new AccountView(id, User.IsInRole(AppRoles.Admin), host.Mode == AppMode.Desktop)
            : NoContent();

    [HttpGet("data")]
    public Task<LocalDataInfo> Info(CancellationToken ct) => data.InfoAsync(ct);

    /// <summary>The person's settings: active profile, theme, bar weight (ADR-025).</summary>
    [HttpGet("settings")]
    public Task<AppSettings> Settings(CancellationToken ct) => data.SettingsAsync(ct);

    /// <summary>Changes the settings present in the request and keeps the rest (DataService.UpdateSettingsAsync).</summary>
    [HttpPatch("settings")]
    public async Task<ActionResult<AppSettings>> UpdateSettings(SettingsInput input, CancellationToken ct)
    {
        var (settings, error) = await data.UpdateSettingsAsync(input, ct);
        return settings is null ? ValidationProblem(detail: error) : settings;
    }

    /// <summary>Downloads a complete backup: the data file itself. Restoring it brings everything back.</summary>
    [HttpGet("backup")]
    public async Task<IActionResult> Backup(CancellationToken ct) =>
        File(await data.BackupAsync(ct), "application/json", DataService.BackupFileName());

    /// <summary>
    /// Replaces all data on this device with a backup, or with a "Download my data" export from the former website accounts.
    /// The current data is first copied to the backups folder, so a restore can be undone.
    /// </summary>
    [HttpPost("restore")]
    [RequestSizeLimit(50_000_000)]
    public async Task<IActionResult> Restore(IFormFile file, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        try
        {
            return Ok(await data.RestoreAsync(buffer.ToArray(), ct));
        }
        catch (InvalidDataException ex)
        {
            return Problem(title: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
