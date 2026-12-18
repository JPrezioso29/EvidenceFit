using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;

namespace EvidenceFit.App.Services;

public sealed record NextExerciseView(
    string ExerciseId,
    string ExerciseName,
    bool IsBodyweight,
    /// <summary>True when the exercise is done with a barbell: the workout screen then offers the plate calculator.</summary>
    bool UsesBarbell,
    Recommendation<PrescriptionValues> Prescription,
    Recommendation<LoadDecision> Load,
    IReadOnlyList<SetLog> LastSets,
    /// <summary>Null unless the exercise has stopped progressing (see StallDetector).</summary>
    Recommendation<StallAdvice>? Stall);

public sealed record NextWorkoutView(string PlanId, int PlanVersion, int DayIndex, string DayName, int DayCount, IReadOnlyList<NextExerciseView> Exercises);

public sealed record LoggedWorkoutView(WorkoutLog Log, IReadOnlyList<NextExerciseView> NextTime);

/// <summary>
/// The feedback loop: show the next session (with loads adjusted from the last logged sets), accept a logged
/// session, and immediately show how each exercise will change next time.
/// </summary>
public sealed class WorkoutService(IProfileStore profiles, IExerciseStore exercises, IPlanStore plans, IWorkoutStore workouts, IEvidenceStore evidence)
{
    /// <summary>Next day = the day after the last one logged on the active plan (wrapping around), or day 0. <paramref name="dayIndex"/> overrides.</summary>
    public async Task<NextWorkoutView?> NextAsync(string userId, int? dayIndex, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        var plan = await plans.GetActiveAsync(userId, ct);
        if (plan is null || plan.Days.Count == 0) return null;

        var index = dayIndex ?? ((await workouts.LastForPlanAsync(userId, plan.Id, ct)) is { } last ? (last.DayIndex + 1) % plan.Days.Count : 0);
        if (index < 0 || index >= plan.Days.Count) throw new ArgumentOutOfRangeException(nameof(dayIndex), "No such day in the plan.");

        var ctx = await evidence.LoadContextAsync(userId, ct);
        var catalog = (await exercises.AllAsync(ct)).ToDictionary(e => e.Id);
        var day = plan.Days[index];
        var inPlan = plan.Days.SelectMany(d => d.Exercises.Select(x => x.ExerciseId)).ToList();
        var items = new List<NextExerciseView>();
        foreach (var planned in day.Exercises)
            items.Add(await BuildAsync(profile, planned, catalog, inPlan, ctx, ct));

        return new(plan.Id, plan.Version, index, day.Name, plan.Days.Count, items);
    }

    /// <summary>The sets entered on the workout screen but not saved yet (ADR-025), or null.</summary>
    public Task<WorkoutDraft?> DraftAsync(string userId, CancellationToken ct) => workouts.GetDraftAsync(userId, ct);

    public async Task SaveDraftAsync(string userId, WorkoutDraft draft, CancellationToken ct)
    {
        if (await profiles.GetAsync(userId, ct) is null) throw new KeyNotFoundException("Profile not found.");
        if (draft.Sets.Count > 100 || draft.Sets.Values.Any(rows => rows.Count > 50))
            throw new UserFacingException(400, "Too many sets in one workout.");
        draft.UserId = userId;
        draft.SavedAtUtc = DateTime.UtcNow;
        await workouts.SaveDraftAsync(draft, ct);
    }

    public Task DeleteDraftAsync(string userId, CancellationToken ct) => workouts.DeleteDraftAsync(userId, ct);

    public async Task<LoggedWorkoutView> LogAsync(string userId, WorkoutLog log, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        var plan = await plans.GetActiveAsync(userId, ct) ?? throw new UserFacingException(409, "Generate a plan before logging workouts.");
        if (log.DayIndex < 0 || log.DayIndex >= plan.Days.Count) throw new ArgumentOutOfRangeException(nameof(log), "No such day in the plan.");

        log.Id = Ids.New();
        log.UserId = userId;
        log.PlanId = plan.Id;
        log.PlanVersion = plan.Version;
        if (log.PerformedAtUtc == default) log.PerformedAtUtc = DateTime.UtcNow;
        log.Exercises = log.Exercises.Where(e => e.Sets.Count > 0).ToList();
        if (log.Exercises.Count == 0)
            throw new UserFacingException(400, "Log at least one set.");

        // Any exercise in the catalog may be logged (users substitute), but unknown ids would be stored as
        // history nothing can ever read back, so they are refused.
        var catalog = (await exercises.AllAsync(ct)).ToDictionary(e => e.Id);
        var unknown = log.Exercises.Select(e => e.ExerciseId).Where(id => !catalog.ContainsKey(id)).Distinct().ToList();
        if (unknown.Count > 0)
            throw new UserFacingException(400, $"Unknown exercise: {string.Join(", ", unknown)}.");

        await workouts.InsertAsync(log, ct);
        // The entries are now a saved workout, so the unsaved copy kept while typing is no longer needed.
        await workouts.DeleteDraftAsync(userId, ct);

        var ctx = await evidence.LoadContextAsync(userId, ct);
        var inPlan = plan.Days.SelectMany(d => d.Exercises.Select(x => x.ExerciseId)).ToList();
        var next = new List<NextExerciseView>();
        foreach (var planned in plan.Days[log.DayIndex].Exercises.Where(p => log.Exercises.Any(e => e.ExerciseId == p.ExerciseId)))
            next.Add(await BuildAsync(profile, planned, catalog, inPlan, ctx, ct));

        return new(log, next);
    }

    public Task<List<WorkoutLog>> HistoryAsync(string userId, int limit, CancellationToken ct) => workouts.RecentAsync(userId, limit, ct);

    public async Task<ProgressView> ProgressAsync(string userId, int weeks, CancellationToken ct)
    {
        var since = ProgressSummary.WeekStart(DateTime.UtcNow).AddDays(-7 * (weeks - 1));
        var logs = await workouts.SinceAsync(userId, since, ct);
        var catalog = (await exercises.AllAsync(ct)).ToDictionary(e => e.Id);
        return ProgressSummary.Build(logs, catalog, await plans.GetActiveAsync(userId, ct));
    }

    /// <summary>How many past sessions the stall check looks at: enough for the threshold plus an earlier best.</summary>
    private const int StallHistory = 12;

    private async Task<NextExerciseView> BuildAsync(UserProfile profile, PlannedExercise planned, Dictionary<string, Exercise> catalog,
        IReadOnlyList<string> inPlan, EvidenceContext ctx, CancellationToken ct)
    {
        catalog.TryGetValue(planned.ExerciseId, out var exercise);
        var sessions = await workouts.RecentSessionsForExerciseAsync(profile.Id, planned.ExerciseId, StallHistory, ct);
        var last = sessions.Count > 0 ? new ExerciseLog { ExerciseId = planned.ExerciseId, Sets = sessions[0].Sets.ToList() } : null;
        var increment = exercise is null ? 2.5 : profile.IncrementFor(exercise);

        var prescriptionChecks = planned.ClaimIds.Select(ctx.Check).ToList();
        var prescription = Recommendation<PrescriptionValues>.FromChecks(prescriptionChecks, () => (
            new PrescriptionValues(planned.Sets, planned.RepMin, planned.RepMax, planned.TargetRirMin, planned.TargetRirMax, planned.RestSeconds),
            $"{planned.Sets} x {planned.RepMin}-{planned.RepMax}"));

        // If the prescription itself is no longer supported, do not give load advice for it either.
        var load = prescription.HasAnswer
            ? ProgressionEngine.Next(planned, exercise, last, increment, ctx, profile.Units)
            : Recommendation<LoadDecision>.NoAnswer("The prescription for this exercise is not currently supported by trusted evidence.");

        var stall = prescription.HasAnswer ? StallDetector.Advise(exercise, sessions, profile, catalog.Values, inPlan, ctx) : null;

        return new(planned.ExerciseId, planned.ExerciseName, exercise?.IsBodyweight ?? false,
            exercise?.Equipment.Contains(Equipment.Barbell) ?? false, prescription, load, last?.Sets ?? [], stall);
    }
}

