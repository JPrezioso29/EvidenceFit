using System.Text.Json;
using EvidenceFit.Infrastructure.Stores;
using EvidenceFit.Infrastructure.Stores.Local;

namespace EvidenceFit.App.Services;

/// <summary>Where the data lives, shown on the "Your data" page so people can find and copy it.</summary>
public sealed record LocalDataInfo(string DataFile, string BackupFolder, DateTime? LastSavedUtc, int Profiles);

/// <summary>A change to the settings: only the fields present are changed. An empty ActiveProfileId clears it.</summary>
public sealed record SettingsInput(string? ActiveProfileId, string? Theme, Dictionary<string, double>? BarWeight);

/// <summary>What a restore brought back.</summary>
public sealed record RestoreResult(int Profiles, int Workouts);

/// <summary>
/// The person's data on this device: where it is, settings, backup and restore. Shared by the desktop app's
/// AccountController and the Android app (request router and share-sheet backup). There are no accounts (ADR-022).
/// </summary>
public sealed class DataService(LocalDataFile data)
{
    public Task<LocalDataInfo> InfoAsync(CancellationToken ct) =>
        // A record, not a tuple: reads return JSON copies, and a tuple's values are fields, which JSON skips.
        data.ReadAsync(d => new LocalDataInfo(data.FilePath, data.BackupDirectory,
            d.Profiles.Count == 0 ? null : d.SavedAtUtc, d.Profiles.Count), ct);

    /// <summary>The person's settings: active profile, theme, bar weight (ADR-025).</summary>
    public Task<AppSettings> SettingsAsync(CancellationToken ct) => data.ReadAsync(d => d.Settings, ct);

    /// <summary>
    /// Changes the settings that are present and keeps the rest, then saves at once. An unknown profile id clears
    /// the active profile; an unknown theme, or a bar weight outside 1-100 kg (1-225 lb), is refused.
    /// </summary>
    public async Task<(AppSettings? Settings, string? Error)> UpdateSettingsAsync(SettingsInput input, CancellationToken ct)
    {
        if (input.Theme is not null and not ("system" or "light" or "dark"))
            return (null, "Theme must be system, light or dark.");
        foreach (var (units, weight) in input.BarWeight ?? [])
        {
            var max = units switch { "Kg" => 100.0, "Lb" => 225.0, _ => double.NaN };
            if (double.IsNaN(max) || weight < 1 || weight > max)
                return (null, "Bar weight must be 1-100 kg or 1-225 lb.");
        }
        var saved = await data.WriteAsync(d =>
        {
            if (input.ActiveProfileId is { } id)
                d.Settings.ActiveProfileId = id == "" || d.Profiles.All(p => p.Id != id) ? null : id;
            if (input.Theme is { } theme) d.Settings.Theme = theme;
            foreach (var (units, weight) in input.BarWeight ?? []) d.Settings.BarWeight[units] = weight;
            return d.Settings;
        }, ct);
        return (saved, null);
    }

    /// <summary>The backup's file name for today.</summary>
    public static string BackupFileName() => $"evidencefit-backup-{DateTime.UtcNow:yyyy-MM-dd}.json";

    /// <summary>A complete backup: the data file itself. Restoring it brings everything back.</summary>
    public async Task<byte[]> BackupAsync(CancellationToken ct)
    {
        var all = await data.ReadAsync(d => d, ct);
        return JsonSerializer.SerializeToUtf8Bytes(all, LocalJson.Options);
    }

    /// <summary>
    /// Replaces all data on this device with a backup, or with a "Download my data" export from the former website
    /// accounts. The current data is first copied to the backups folder, so a restore can be undone.
    /// Throws <see cref="InvalidDataException"/> (with a message for the person) when the file is not a backup.
    /// </summary>
    public async Task<RestoreResult> RestoreAsync(byte[] file, CancellationToken ct)
    {
        var restored = BackupFile.Parse(file);
        await data.ReplaceAllAsync(restored, ct);
        return new RestoreResult(restored.Profiles.Count, restored.Workouts.Count);
    }
}
