using EvidenceFit.App.Services;
using EvidenceFit.App.Contracts;
using EvidenceFit.Api.Services;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

[ApiController]
[Route("api/profiles/{userId}/plan")]
public sealed class PlanController(PlanService plans) : ControllerBase
{
    /// <summary>The active plan with every prescription re-checked against current evidence. 204 if no plan yet.</summary>
    [HttpGet]
    public async Task<ActionResult<PlanView>> GetActive(string userId, CancellationToken ct) =>
        await plans.GetActiveAsync(userId, ct) is { } view ? view : NoContent();

    /// <summary>Generates a new plan version. 422 with the reason when no evidence-backed plan can be produced.</summary>
    [HttpPost("generate")]
    public async Task<ActionResult<PlanView>> Generate(string userId, CancellationToken ct)
    {
        var (view, error) = await plans.GenerateAsync(userId, "Generated from profile", ct);
        return view is not null ? view : Problem(title: "No plan could be produced", detail: error, statusCode: 422);
    }

    [HttpGet("history")]
    public async Task<IEnumerable<object>> History(string userId, CancellationToken ct) =>
        (await plans.HistoryAsync(userId, ct)).Select(p => new { p.Id, p.Version, p.IsActive, p.CreatedAtUtc, p.SplitName, p.Origin });

    [HttpGet("adjustments")]
    public Task<List<AdjustmentRequest>> Adjustments(string userId, CancellationToken ct) => plans.AdjustmentsAsync(userId, ct);

    /// <summary>Applies a user-requested change. Always 200: the outcome (Applied / Rejected / Recorded) is in the body.</summary>
    [HttpPost("adjustments")]
    public Task<AdjustmentOutcome> Adjust(string userId, AdjustmentInput input, CancellationToken ct) =>
        plans.AdjustAsync(userId, new AdjustmentRequest
        {
            Type = input.Type,
            DaysPerWeek = input.DaysPerWeek,
            ExerciseId = input.ExerciseId,
            Equipment = input.Equipment,
            Muscle = input.Muscle,
            UserNote = input.UserNote?.Trim(),
        }, ct);
}

[ApiController]
[Route("api/profiles/{userId}/workouts")]
public sealed class WorkoutsController(WorkoutService workouts) : ControllerBase
{
    /// <summary>The next session with loads adjusted from logged history. Pass ?day=N to pick a different day. 204 if no plan.</summary>
    [HttpGet("next")]
    public async Task<ActionResult<NextWorkoutView>> Next(string userId, [FromQuery] int? day, CancellationToken ct) =>
        await workouts.NextAsync(userId, day, ct) is { } view ? view : NoContent();

    /// <summary>Logs a session and returns how each exercise will change next time.</summary>
    [HttpPost]
    public Task<LoggedWorkoutView> Log(string userId, WorkoutInput input, CancellationToken ct) =>
        workouts.LogAsync(userId, new WorkoutLog
        {
            DayIndex = input.DayIndex,
            PerformedAtUtc = input.PerformedAtUtc?.ToUniversalTime() ?? DateTime.UtcNow,
            Notes = input.Notes,
            Exercises = input.Exercises.Select(e => new ExerciseLog
            {
                ExerciseId = e.ExerciseId,
                Sets = e.Sets.Select(s => new SetLog { WeightKg = s.WeightKg, Reps = s.Reps, Rir = s.Rir }).ToList(),
            }).ToList(),
        }, ct);

    /// <summary>Sets entered but not saved yet (ADR-025); 204 when there are none.</summary>
    [HttpGet("draft")]
    public async Task<ActionResult<WorkoutDraft>> Draft(string userId, CancellationToken ct) =>
        await workouts.DraftAsync(userId, ct) is { } draft ? draft : NoContent();

    /// <summary>Saves the workout screen's entries as they are typed, so closing the app loses nothing.</summary>
    [HttpPut("draft")]
    public async Task<IActionResult> SaveDraft(string userId, WorkoutDraft draft, CancellationToken ct)
    {
        await workouts.SaveDraftAsync(userId, draft, ct);
        return NoContent();
    }

    [HttpDelete("draft")]
    public async Task<IActionResult> DeleteDraft(string userId, CancellationToken ct)
    {
        await workouts.DeleteDraftAsync(userId, ct);
        return NoContent();
    }

    [HttpGet]
    public Task<List<WorkoutLog>> History(string userId, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        workouts.HistoryAsync(userId, Math.Clamp(limit, 1, 200), ct);

    /// <summary>Chart data for the last <paramref name="weeks"/> weeks (1-104): per-exercise top sets and weekly sets per muscle.</summary>
    [HttpGet("progress")]
    public Task<ProgressView> Progress(string userId, [FromQuery] int weeks = 12, CancellationToken ct = default) =>
        workouts.ProgressAsync(userId, Math.Clamp(weeks, 1, 104), ct);
}

[ApiController]
[Route("api/profiles/{userId}/guidance")]
public sealed class GuidanceController(GuidanceService guidance) : ControllerBase
{
    [HttpGet]
    public Task<GuidanceView> Get(string userId, CancellationToken ct) => guidance.GetAsync(userId, ct);

    [HttpPost("bodyweight")]
    public async Task<GuidanceView> LogWeight(string userId, BodyweightInput input, CancellationToken ct)
    {
        await guidance.LogWeightAsync(userId, input.DateUtc == default ? DateTime.UtcNow : input.DateUtc, input.WeightKg, ct);
        return await guidance.GetAsync(userId, ct);
    }
}
