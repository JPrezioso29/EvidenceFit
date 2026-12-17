using EvidenceFit.Api.Contracts;
using EvidenceFit.Api.Identity;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

/// <summary>
/// Training profiles of the signed-in account (one account may keep several, see docs/DECISIONS.md, ADR-011).
/// The route parameter is named {userId} like every other profile route so <see cref="ProfileOwnershipFilter"/>
/// checks ownership before these actions run. Editing a profile does not change the active plan; the UI offers
/// "Regenerate plan" so the user decides when their plan changes.
/// </summary>
[ApiController]
[Route("api/profiles")]
public sealed class ProfilesController(IProfileStore profiles, IPersonalDataStore personalData) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<object>> List(CancellationToken ct) =>
        (await profiles.ListForOwnerAsync(User.AccountId()!, ct)).Select(p => new { p.Id, p.DisplayName });

    [HttpGet("{userId}")]
    public async Task<ActionResult<UserProfile>> Get(string userId, CancellationToken ct) =>
        await profiles.GetAsync(userId, ct) is { } p ? p : NotFound();

    [HttpPost]
    public async Task<ActionResult<UserProfile>> Create(ProfileInput input, CancellationToken ct)
    {
        var profile = new UserProfile { OwnerId = User.AccountId()!, LoadIncrementsKg = UserProfile.DefaultIncrements(input.Units) };
        if (Apply(profile, input) is { } error) return ValidationProblem(error);
        await profiles.InsertAsync(profile, ct);
        return CreatedAtAction(nameof(Get), new { userId = profile.Id }, profile);
    }

    /// <summary>Permanently deletes this profile and all of its plans, workouts, bodyweight, requests and rules.</summary>
    [HttpDelete("{userId}")]
    public async Task<IActionResult> Delete(string userId, CancellationToken ct)
    {
        await personalData.DeleteProfileAsync(userId, ct);
        return NoContent();
    }

    [HttpPut("{userId}")]
    public async Task<ActionResult<UserProfile>> Update(string userId, ProfileInput input, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct);
        if (profile is null) return NotFound();
        if (Apply(profile, input) is { } error) return ValidationProblem(error);
        await profiles.ReplaceAsync(profile, ct);
        return profile;
    }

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

[ApiController]
[Route("api/exercises")]
public sealed class ExercisesController(IExerciseStore exercises) : ControllerBase
{
    [HttpGet]
    public Task<List<Exercise>> List(CancellationToken ct) => exercises.AllAsync(ct);
}
