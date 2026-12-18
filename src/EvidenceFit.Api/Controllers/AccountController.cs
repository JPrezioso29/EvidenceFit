using System.Text.Json;
using EvidenceFit.Api.Access;
using EvidenceFit.Infrastructure.Stores;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

/// <summary>Where the data lives, shown on the "Your data" page so people can find and copy it.</summary>
public sealed record LocalDataInfo(string DataFile, string BackupFolder, DateTime? LastSavedUtc, int Profiles);

/// <summary>What the screens need to know about the caller. There are no accounts (ADR-022).</summary>
/// <param name="Id">The owner id profiles are stored under (always <c>LocalOwner.Id</c>).</param>
/// <param name="IsAdmin">True in the developer's workbench: shows the Developer page.</param>
/// <param name="IsDesktopApp">True in the installed app's window, which has no address bar: links open in the browser.</param>
public sealed record AccountView(string Id, bool IsAdmin, bool IsDesktopApp);

/// <summary>A change to the settings: only the fields present are changed. An empty ActiveProfileId clears it.</summary>
public sealed record SettingsInput(string? ActiveProfileId, string? Theme, Dictionary<string, double>? BarWeight);

/// <summary>
/// The person's data on this device: where it is, backup, and restore. The same in both hosts; there is nothing
/// to register, sign in to, or sign out of.
/// </summary>
[ApiController]
[Route("api/account")]
public sealed class AccountController(LocalDataFile data, HostMode host) : ControllerBase
{
    /// <summary>The caller, or 204 when the request did not get in (desktop: no launch secret).</summary>
    [HttpGet("me")]
    [AllowAnonymous]
    public ActionResult<AccountView> Me() =>
        User.AccountId() is { } id
            ? new AccountView(id, User.IsInRole(AppRoles.Admin), host.Mode == AppMode.Desktop)
            : NoContent();

    [HttpGet("data")]
    public async Task<LocalDataInfo> Info(CancellationToken ct)
    {
        // A record, not a tuple: reads return JSON copies, and a tuple's values are fields, which JSON skips.
        return await data.ReadAsync(d => new LocalDataInfo(data.FilePath, data.BackupDirectory,
            d.Profiles.Count == 0 ? null : d.SavedAtUtc, d.Profiles.Count), ct);
    }

    /// <summary>The person's settings: active profile, theme, bar weight (ADR-025).</summary>
    [HttpGet("settings")]
    public Task<AppSettings> Settings(CancellationToken ct) => data.ReadAsync(d => d.Settings, ct);

    /// <summary>
    /// Changes the settings that are present in the request and keeps the rest, then saves at once. An unknown
    /// profile id or theme, or a bar weight outside 1-100 kg (1-225 lb), is refused.
    /// </summary>
    [HttpPatch("settings")]
    public async Task<ActionResult<AppSettings>> UpdateSettings(SettingsInput input, CancellationToken ct)
    {
        if (input.Theme is not null and not ("system" or "light" or "dark"))
            return ValidationProblem(detail: "Theme must be system, light or dark.");
        foreach (var (units, weight) in input.BarWeight ?? [])
        {
            var max = units switch { "Kg" => 100.0, "Lb" => 225.0, _ => double.NaN };
            if (double.IsNaN(max) || weight < 1 || weight > max)
                return ValidationProblem(detail: "Bar weight must be 1-100 kg or 1-225 lb.");
        }
        return await data.WriteAsync(d =>
        {
            if (input.ActiveProfileId is { } id)
                d.Settings.ActiveProfileId = id == "" || d.Profiles.All(p => p.Id != id) ? null : id;
            if (input.Theme is { } theme) d.Settings.Theme = theme;
            foreach (var (units, weight) in input.BarWeight ?? []) d.Settings.BarWeight[units] = weight;
            return d.Settings;
        }, ct);
    }

    /// <summary>Downloads a complete backup: the data file itself. Restoring it brings everything back.</summary>
    [HttpGet("backup")]
    public async Task<IActionResult> Backup(CancellationToken ct)
    {
        var all = await data.ReadAsync(d => d, ct);
        return File(JsonSerializer.SerializeToUtf8Bytes(all, LocalJson.Options), "application/json",
            $"evidencefit-backup-{DateTime.UtcNow:yyyy-MM-dd}.json");
    }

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
        PersonalData restored;
        try
        {
            restored = BackupFile.Parse(buffer.ToArray());
        }
        catch (InvalidDataException ex)
        {
            return Problem(title: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        await data.ReplaceAllAsync(restored, ct);
        return Ok(new { profiles = restored.Profiles.Count, workouts = restored.Workouts.Count });
    }
}
