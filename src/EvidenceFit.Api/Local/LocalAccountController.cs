using System.Text.Json;
using EvidenceFit.Api.Controllers;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Local;

/// <summary>Where the data lives, shown on the "Your data" page so people can find and copy it.</summary>
public sealed record LocalDataInfo(string DataFile, string BackupFolder, DateTime? LastSavedUtc, int Profiles);

/// <summary>
/// The installed app's stand-in for the account endpoints: same route (api/account), so the React app needs only
/// small changes. There is nothing to register, sign in to, or sign out of; data management is backup and restore.
/// </summary>
[ApiController]
[Route("api/account")]
[LocalOnly]
public sealed class LocalAccountController(LocalDataFile data) : ControllerBase
{
    /// <summary>"Who is signed in": always the device's owner when the request carries this launch's secret.</summary>
    [HttpGet("me")]
    [AllowAnonymous]
    public ActionResult<AccountView> Me() =>
        User.Identity?.IsAuthenticated == true ? new AccountView(LocalOwner.Id, "", false, IsLocal: true) : NoContent();

    [HttpGet("data")]
    public async Task<LocalDataInfo> Info(CancellationToken ct)
    {
        // A record, not a tuple: reads return JSON copies, and a tuple's values are fields, which JSON skips.
        return await data.ReadAsync(d => new LocalDataInfo(data.FilePath, data.BackupDirectory,
            d.Profiles.Count == 0 ? null : d.SavedAtUtc, d.Profiles.Count), ct);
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
    /// Replaces all data on this device with a backup, or with a "Download my data" export from the website.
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

public sealed class OpenLinkInput
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(2000)]
    public string Url { get; set; } = "";
}

/// <summary>
/// Opens a link (a cited paper, a licence) in the person's own web browser. The app's window is not a browser:
/// it has no address bar or back button, so outside pages must not open inside it.
/// Only http and https addresses are accepted, so this cannot be used to start programs or open files.
/// </summary>
[ApiController]
[Route("api/shell")]
[LocalOnly]
public sealed class ShellController(ILogger<ShellController> log) : ControllerBase
{
    [HttpPost("open")]
    public IActionResult Open(OpenLinkInput input)
    {
        if (!Uri.TryCreate(input.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return Problem(title: "Only web addresses (http or https) can be opened.", statusCode: StatusCodes.Status400BadRequest);
        try
        {
            // UseShellExecute hands the address to the system: the default browser on Windows, "open" on macOS,
            // xdg-open on Linux.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return NoContent();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.LogWarning(ex, "Could not open a link in the browser");
            return Problem(title: "The link could not be opened in your browser.", statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
