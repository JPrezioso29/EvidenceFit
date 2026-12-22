using EvidenceFit.App.Contracts;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;

namespace EvidenceFit.App.Services;

/// <summary>One line of the profile list.</summary>
public sealed record ProfileSummary(string Id, string DisplayName);

/// <summary>
/// Training profiles on this device (several are allowed, ADR-011). Shared by the desktop app's ProfilesController
/// and the Android app's request router. Editing a profile does not change the active plan; the screens offer
/// "Regenerate plan" so the person decides when their plan changes.
/// </summary>
public sealed class ProfileService(IProfileStore profiles, IPersonalDataStore personalData)
{
    public async Task<List<ProfileSummary>> ListAsync(string ownerId, CancellationToken ct) =>
        (await profiles.ListForOwnerAsync(ownerId, ct)).Select(p => new ProfileSummary(p.Id, p.DisplayName)).ToList();

    public Task<UserProfile?> GetAsync(string profileId, CancellationToken ct) => profiles.GetAsync(profileId, ct);

    /// <summary>Creates a profile, or returns the reason it was refused.</summary>
    public async Task<(UserProfile? Profile, string? Error)> CreateAsync(string ownerId, ProfileInput input, CancellationToken ct)
    {
        var profile = new UserProfile { OwnerId = ownerId, LoadIncrementsKg = UserProfile.DefaultIncrements(input.Units) };
        if (Apply(profile, input) is { } error) return (null, error);
        await profiles.InsertAsync(profile, ct);
        return (profile, null);
    }

    /// <summary>Changes a profile. Throws KeyNotFoundException (404) for an unknown profile.</summary>
    public async Task<(UserProfile? Profile, string? Error)> UpdateAsync(string profileId, ProfileInput input, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(profileId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        if (Apply(profile, input) is { } error) return (null, error);
        await profiles.ReplaceAsync(profile, ct);
        return (profile, null);
    }

    /// <summary>Permanently deletes this profile and all of its plans, workouts, bodyweight, requests and rules.</summary>
    public Task DeleteAsync(string profileId, CancellationToken ct) => personalData.DeleteProfileAsync(profileId, ct);

    private static string? Apply(UserProfile p, ProfileInput i)
    {
        if (i.LoadIncrementsKg is { } inc)
        {
            if (inc.Any(kv => !Enum.TryParse<Equipment>(kv.Key, out _) || kv.Value is <= 0 or > 50))
                return "Load increments must be keyed by equipment name and between 0 and 50 kg.";
            p.LoadIncrementsKg = new(inc);
        }

        p.DisplayName = i.DisplayName.Trim();
        p.Sex = i.Sex;
        p.BirthYear = i.BirthYear;
        p.HeightCm = i.HeightCm;
        p.BodyweightKg = i.BodyweightKg;
        p.Experience = i.Experience;
        p.Goal = i.Goal;
        p.DaysPerWeek = i.DaysPerWeek;
        p.Units = i.Units;
        // Bodyweight is always available: everyone can do a push-up without buying anything.
        p.AvailableEquipment = i.AvailableEquipment.Append(Equipment.Bodyweight).Distinct().ToList();
        p.MaintenanceCaloriesKcal = i.MaintenanceCaloriesKcal;
        return null;
    }
}
