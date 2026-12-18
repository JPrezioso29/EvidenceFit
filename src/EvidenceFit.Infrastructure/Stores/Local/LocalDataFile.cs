using System.Text.Json;
using System.Text.Json.Serialization;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Nutrition;
using EvidenceFit.Core.Training;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Infrastructure.Stores.Local;

/// <summary>Bound from the "Local" configuration section of the installed app.</summary>
public sealed class LocalOptions
{
    /// <summary>
    /// Folder for the user's data file and its automatic backups. Empty means Documents/<see cref="FolderName"/>:
    /// a place users can see, copy and (with OneDrive or similar) have synced, unlike hidden app folders.
    /// </summary>
    public string DataDirectory { get; set; } = "";

    /// <summary>
    /// The folder's name inside Documents. The developer's workbench sets "EvidenceFit-Developer" (its
    /// appsettings.json), so test profiles never mix with the developer's own installed app's data.
    /// </summary>
    public string FolderName { get; set; } = "EvidenceFit";

    /// <summary>The evidence bundle shipped with the app. Empty means "evidence.json" next to the program.</summary>
    public string EvidenceFile { get; set; } = "";

    /// <summary>How many daily backup copies to keep.</summary>
    public int KeepDailyBackups { get; set; } = 14;

    public string ResolveDataDirectory() =>
        string.IsNullOrWhiteSpace(DataDirectory) ? Path.Combine(DocumentsFolder(), FolderName) : DataDirectory;

    /// <summary>
    /// The user's Documents folder. Windows and macOS report it directly. On Linux .NET reports the home folder
    /// itself, so use ~/Documents when it exists (it does on desktop Linux), else the home folder.
    /// </summary>
    public static string DocumentsFolder()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!OperatingSystem.IsLinux()) return documents;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var linuxDocuments = Path.Combine(home, "Documents");
        return Directory.Exists(linuxDocuments) ? linuxDocuments : home;
    }
}

/// <summary>
/// Everything personal the installed app stores, in one document. It is also the backup format: a backup is
/// exactly this file, so restoring one is "replace the document".
/// </summary>
public sealed class PersonalData
{
    public const int CurrentFormat = 1;
    public int FormatVersion { get; set; } = CurrentFormat;
    public DateTime SavedAtUtc { get; set; }
    public List<UserProfile> Profiles { get; set; } = [];
    public List<TrainingPlan> Plans { get; set; } = [];
    public List<WorkoutLog> Workouts { get; set; } = [];
    public List<BodyweightEntry> Bodyweight { get; set; } = [];
    public List<AdjustmentRequest> Adjustments { get; set; } = [];
    /// <summary>The user's own whitelist/blacklist rules (scope User).</summary>
    public List<SourceRule> SourceRules { get; set; } = [];
    /// <summary>
    /// Display settings, kept here rather than in the window's browser storage: the installed app gets a new
    /// address (port) every start, and browser storage is tied to the address, so it would be forgotten.
    /// </summary>
    public AppSettings Settings { get; set; } = new();
    /// <summary>Sets entered on the workout screen but not saved yet, at most one per profile.</summary>
    public List<WorkoutDraft> WorkoutDrafts { get; set; } = [];
}

public static class LocalJson
{
    /// <summary>Same shape as the API's JSON: camelCase names, enums as strings. Indented so a person can read a backup.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Deep copy. Stores hand out copies, as a database would, so a caller changing an object it read cannot
    /// change stored data without saving it.
    /// </summary>
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, Options), Options)!;
}

/// <summary>The data file was saved by a newer version of the app. It is left untouched.</summary>
public sealed class NewerDataFileException(string path) : InvalidOperationException(
    $"Your data file ({path}) was saved by a newer version of EvidenceFit. Install that version (or a later one) " +
    "to open it. The file has not been changed.");

/// <summary>
/// The user's data file (evidencefit-data.json) with safe reads and writes. Design (ADR-020):
/// <list type="bullet">
///   <item>Held in memory; every change is written straight away, under one lock, so writes never interleave.</item>
///   <item>Writes go to a temporary file which then replaces the real one, so a crash or power cut leaves either
///         the old or the new file, never half of one.</item>
///   <item>Before the first write of each day, the current file is copied to backups\ (the last
///         <see cref="LocalOptions.KeepDailyBackups"/> days are kept).</item>
///   <item>A file that cannot be read is never overwritten: it is set aside as *.unreadable-*.json and the newest
///         readable backup is loaded instead, with a warning in the log.</item>
/// </list>
/// </summary>
public sealed class LocalDataFile(IOptions<LocalOptions> options, ILogger<LocalDataFile> log)
{
    public const string FileName = "evidencefit-data.json";
    private readonly SemaphoreSlim _lock = new(1, 1);
    private PersonalData? _data;

    public string Directory => options.Value.ResolveDataDirectory();
    public string FilePath => Path.Combine(Directory, FileName);
    public string BackupDirectory => Path.Combine(Directory, "backups");

    /// <summary>
    /// Runs a read and returns a JSON copy of its result. Return classes or records, never tuples: a tuple's
    /// values are fields, which the copy leaves out.
    /// </summary>
    public async Task<T> ReadAsync<T>(Func<PersonalData, T> read, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return LocalJson.Clone(read(Load()));
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Applies a change and saves the file before returning.</summary>
    public async Task<T> WriteAsync<T>(Func<PersonalData, T> change, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var data = Load();
            var result = change(data);
            Save(data);
            return result;
        }
        finally
        {
            _lock.Release();
        }
    }

    public Task WriteAsync(Action<PersonalData> change, CancellationToken ct = default) =>
        WriteAsync(d => { change(d); return true; }, ct);

    /// <summary>Replaces all data with a restored backup. The current file is backed up first, so a restore can be undone.</summary>
    public async Task ReplaceAllAsync(PersonalData restored, CancellationToken ct = default)
    {
        if (restored.FormatVersion > PersonalData.CurrentFormat)
            throw new InvalidOperationException("This backup was made by a newer version of EvidenceFit. Update the app, then restore it.");
        await _lock.WaitAsync(ct);
        try
        {
            Load();
            if (File.Exists(FilePath))
                File.Copy(FilePath, Path.Combine(EnsureBackupDirectory(), $"before-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json"), overwrite: true);
            _data = restored;
            Save(restored, skipDailyBackup: true);
        }
        finally
        {
            _lock.Release();
        }
    }

    private PersonalData Load()
    {
        if (_data is not null) return _data;
        System.IO.Directory.CreateDirectory(Directory);
        if (!File.Exists(FilePath)) return _data = new PersonalData();

        if (TryRead(FilePath, out var data))
        {
            // A file from a newer version of the app may hold things this version does not know about; saving it
            // here would drop them. Refuse, and leave the file exactly as it is (ADR-026).
            if (data.FormatVersion > PersonalData.CurrentFormat)
                throw new NewerDataFileException(FilePath);
            if (data.FormatVersion < PersonalData.CurrentFormat)
            {
                // An upgrade: keep a copy of the file as the older version wrote it before anything is changed.
                var before = Path.Combine(EnsureBackupDirectory(),
                    $"evidencefit-data.before-format-{PersonalData.CurrentFormat}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
                File.Copy(FilePath, before);
                log.LogInformation("Upgrading the data file from format {Old} to {New}; the old file was copied to {Copy}.",
                    data.FormatVersion, PersonalData.CurrentFormat, before);
            }
            return _data = data;
        }

        // Never overwrite a file we could not read: keep it for recovery, then fall back to the newest backup.
        var aside = Path.Combine(Directory, $"evidencefit-data.unreadable-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        File.Move(FilePath, aside);
        foreach (var backup in BackupFilesNewestFirst())
        {
            if (!TryRead(backup, out var restored)) continue;
            log.LogWarning("The data file could not be read and was kept as {Aside}. Loaded the backup {Backup} instead.", aside, backup);
            _data = restored;
            Save(restored, skipDailyBackup: true);
            return _data;
        }
        throw new InvalidOperationException(
            $"The data file could not be read and no readable backup exists. It was kept as {aside} so nothing is lost.");
    }

    private static bool TryRead(string path, out PersonalData data)
    {
        try
        {
            data = JsonSerializer.Deserialize<PersonalData>(File.ReadAllBytes(path), LocalJson.Options) ?? new PersonalData();
            return true;
        }
        catch (JsonException)
        {
            data = null!;
            return false;
        }
    }

    private void Save(PersonalData data, bool skipDailyBackup = false)
    {
        if (!skipDailyBackup) DailyBackup();
        data.SavedAtUtc = DateTime.UtcNow;
        data.FormatVersion = PersonalData.CurrentFormat; // the file is now in this version's format
        var temp = FilePath + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, data, LocalJson.Options);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, FilePath, overwrite: true);
    }

    private void DailyBackup()
    {
        if (!File.Exists(FilePath)) return;
        var today = Path.Combine(EnsureBackupDirectory(), $"evidencefit-data-{DateTime.UtcNow:yyyy-MM-dd}.json");
        if (File.Exists(today)) return;
        File.Copy(FilePath, today);
        // Daily copies are named by date, so name order is age order. Restore safety copies are kept.
        var daily = System.IO.Directory.GetFiles(BackupDirectory, "evidencefit-data-*.json").OrderDescending();
        foreach (var old in daily.Skip(Math.Max(1, options.Value.KeepDailyBackups)))
            File.Delete(old);
    }

    private string EnsureBackupDirectory()
    {
        System.IO.Directory.CreateDirectory(BackupDirectory);
        return BackupDirectory;
    }

    private IEnumerable<string> BackupFilesNewestFirst() =>
        System.IO.Directory.Exists(BackupDirectory)
            ? System.IO.Directory.GetFiles(BackupDirectory, "*.json").OrderByDescending(File.GetLastWriteTimeUtc)
            : [];
}
