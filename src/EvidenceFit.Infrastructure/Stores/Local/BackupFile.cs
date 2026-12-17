using System.Text.Json;
using System.Text.Json.Nodes;
using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Infrastructure.Stores.Local;

/// <summary>
/// Reads a file the user chose to restore. Two kinds are accepted:
/// <list type="bullet">
///   <item>a backup from the installed app (the data file itself, or a copy from the backups folder);</item>
///   <item>a "Download my data" export from the website, so people can move from the website to the installed app.</item>
/// </list>
/// Either way the result belongs to this device's single owner, <see cref="LocalOwner.Id"/>.
/// </summary>
public static class BackupFile
{
    public static PersonalData Parse(byte[] json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("This file is not an EvidenceFit backup (it is not valid JSON).");
        }
        if (root is not JsonObject obj) throw new InvalidDataException("This file is not an EvidenceFit backup.");

        PersonalData data;
        if (obj.ContainsKey("formatVersion") && obj.ContainsKey("profiles"))
        {
            data = obj.Deserialize<PersonalData>(LocalJson.Options) ?? throw new InvalidDataException("The backup is empty.");
        }
        else if (obj.ContainsKey("exportedAtUtc") && obj["profiles"] is JsonArray)
        {
            var export = obj.Deserialize<WebsiteExport>(LocalJson.Options) ?? throw new InvalidDataException("The export is empty.");
            data = new PersonalData();
            foreach (var p in export.Profiles)
            {
                data.Profiles.Add(p.Profile);
                data.Plans.AddRange(p.Plans);
                data.Workouts.AddRange(p.Workouts);
                data.Bodyweight.AddRange(p.Bodyweight);
                data.Adjustments.AddRange(p.Adjustments);
                data.SourceRules.AddRange(p.SourceRules);
            }
        }
        else
        {
            throw new InvalidDataException("This file is not an EvidenceFit backup or website export.");
        }

        if (data.FormatVersion > PersonalData.CurrentFormat)
            throw new InvalidDataException("This backup was made by a newer version of EvidenceFit. Update the app, then restore it.");

        // Everything restored belongs to this device's owner; only personal rules are personal data.
        foreach (var p in data.Profiles) p.OwnerId = LocalOwner.Id;
        data.SourceRules.RemoveAll(r => r.Scope != RuleScope.User);
        var profileIds = data.Profiles.Select(p => p.Id).ToHashSet();
        if (data.Plans.Any(x => !profileIds.Contains(x.UserId)) || data.Workouts.Any(x => !profileIds.Contains(x.UserId)))
            throw new InvalidDataException("The backup is incomplete: it has workouts or plans for a profile it does not contain.");
        data.FormatVersion = PersonalData.CurrentFormat;
        return data;
    }

    private sealed record WebsiteExport(List<ProfileData> Profiles);
}

/// <summary>The installed app has one user and no accounts. Every profile on the device belongs to this owner.</summary>
public static class LocalOwner
{
    public const string Id = "local";
}
