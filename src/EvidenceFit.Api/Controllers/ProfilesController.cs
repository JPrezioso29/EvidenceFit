using EvidenceFit.App.Contracts;
using EvidenceFit.App.Services;
using EvidenceFit.Api.Access;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

/// <summary>
/// Training profiles on this device (several are allowed, ADR-011). The route parameter is named {userId} like every
/// other profile route so <see cref="ProfileOwnershipFilter"/> checks the profile before these actions run.
/// The logic is in EvidenceFit.App/Services/ProfileService.cs, shared with the Android app.
/// </summary>
[ApiController]
[Route("api/profiles")]
public sealed class ProfilesController(ProfileService profiles) : ControllerBase
{
    [HttpGet]
    public Task<List<ProfileSummary>> List(CancellationToken ct) => profiles.ListAsync(User.AccountId()!, ct);

    [HttpGet("{userId}")]
    public async Task<ActionResult<UserProfile>> Get(string userId, CancellationToken ct) =>
        await profiles.GetAsync(userId, ct) is { } p ? p : NotFound();

    [HttpPost]
    public async Task<ActionResult<UserProfile>> Create(ProfileInput input, CancellationToken ct)
    {
        var (profile, error) = await profiles.CreateAsync(User.AccountId()!, input, ct);
        return profile is null ? ValidationProblem(error) : CreatedAtAction(nameof(Get), new { userId = profile.Id }, profile);
    }

    /// <summary>Permanently deletes this profile and all of its plans, workouts, bodyweight, requests and rules.</summary>
    [HttpDelete("{userId}")]
    public async Task<IActionResult> Delete(string userId, CancellationToken ct)
    {
        await profiles.DeleteAsync(userId, ct);
        return NoContent();
    }

    [HttpPut("{userId}")]
    public async Task<ActionResult<UserProfile>> Update(string userId, ProfileInput input, CancellationToken ct)
    {
        var (profile, error) = await profiles.UpdateAsync(userId, input, ct);
        return profile is null ? ValidationProblem(error) : profile;
    }
}

[ApiController]
[Route("api/exercises")]
public sealed class ExercisesController(IExerciseStore exercises) : ControllerBase
{
    [HttpGet]
    public Task<List<Exercise>> List(CancellationToken ct) => exercises.AllAsync(ct);
}
