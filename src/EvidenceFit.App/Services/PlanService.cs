using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;

namespace EvidenceFit.App.Services;

public sealed record AdjustmentOutcome(AdjustmentRequest Request, PlanView? Plan);

/// <summary>
/// Plan feature orchestration: load data, call the pure Core engines, save results.
/// Pattern used by every service: (1) load profile + evidence context, (2) run engine, (3) persist, (4) present.
/// </summary>
public sealed class PlanService(IProfileStore profiles, IExerciseStore exercises, IPlanStore plans, IEvidenceStore evidence, IAdjustmentStore adjustments)
{
    public async Task<PlanView?> GetActiveAsync(string userId, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        var plan = await plans.GetActiveAsync(userId, ct);
        if (plan is null) return null;
        var ctx = await evidence.LoadContextAsync(userId, ct);
        return PlanPresenter.Present(plan, profile, ctx);
    }

    public async Task<List<TrainingPlan>> HistoryAsync(string userId, CancellationToken ct) => await plans.HistoryAsync(userId, ct);

    /// <summary>Generates and saves a new plan version from the current profile. Returns the reason if no plan can be produced.</summary>
    public async Task<(PlanView? Plan, string? Error)> GenerateAsync(string userId, string origin, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        var ctx = await evidence.LoadContextAsync(userId, ct);
        var result = PlanGenerator.Generate(profile, await exercises.AllAsync(ct), ctx);
        if (!result.Succeeded) return (null, result.NoPlanReason);

        result.Plan!.Origin = origin;
        await plans.SaveNewVersionAsync(result.Plan, ct);
        return (PlanPresenter.Present(result.Plan, profile, ctx), null);
    }

    /// <summary>
    /// Applies a user's adjustment request: change a copy of the profile, regenerate, and only if a plan can be
    /// produced save the profile and the new plan version. Every request is recorded with its outcome.
    /// </summary>
    public async Task<AdjustmentOutcome> AdjustAsync(string userId, AdjustmentRequest request, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        var catalog = await exercises.AllAsync(ct);
        var ctx = await evidence.LoadContextAsync(userId, ct);
        request.UserId = userId;
        request.CreatedAtUtc = DateTime.UtcNow;

        var applied = AdjustmentEngine.Apply(profile, request, catalog, ctx);
        PlanView? view = null;

        if (request.Type == AdjustmentType.Note)
        {
            request.Status = AdjustmentStatus.Recorded;
            request.Outcome = applied.Description;
        }
        else if (applied.Error is not null)
        {
            request.Status = AdjustmentStatus.Rejected;
            request.Outcome = applied.Error;
        }
        else
        {
            var result = PlanGenerator.Generate(applied.UpdatedProfile!, catalog, ctx);
            if (!result.Succeeded)
            {
                request.Status = AdjustmentStatus.Rejected;
                request.Outcome = $"Not applied: {result.NoPlanReason}";
            }
            else
            {
                await profiles.ReplaceAsync(applied.UpdatedProfile!, ct);
                result.Plan!.Origin = $"Adjustment: {applied.Description}";
                await plans.SaveNewVersionAsync(result.Plan, ct);
                request.Status = AdjustmentStatus.Applied;
                request.Outcome = applied.Description;
                request.ResultingPlanId = result.Plan.Id;
                request.ResultingPlanVersion = result.Plan.Version;
                view = PlanPresenter.Present(result.Plan, applied.UpdatedProfile!, ctx);
            }
        }

        await adjustments.InsertAsync(request, ct);
        return new(request, view);
    }

    public Task<List<AdjustmentRequest>> AdjustmentsAsync(string userId, CancellationToken ct) => adjustments.ForUserAsync(userId, ct);
}
