using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Core.Training;

public sealed record PrescriptionValues(int Sets, int RepMin, int RepMax, int? TargetRirMin, int? TargetRirMax, int? RestSeconds);

public sealed record PlannedExerciseView(
    string ExerciseId, string ExerciseName, Muscle PrimaryMuscle, bool IsCompound, Recommendation<PrescriptionValues> Prescription);

public sealed record PlanDayView(int Index, string Name, IReadOnlyList<PlannedExerciseView> Exercises);

public sealed record PlanView(
    string PlanId,
    int Version,
    DateTime CreatedAtUtc,
    string SplitName,
    string Origin,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Recommendation<string>> Rationale,
    IReadOnlyList<PlanDayView> Days,
    bool HasUnsupportedParts);

/// <summary>
/// Turns a stored plan into what the user sees, re-checking evidence at read time.
///
/// Why re-check instead of storing citations with the plan? If a user blacklists a source today, a plan
/// generated last month must stop showing advice that depended on it. Each prescription is therefore
/// shown only if all of its claims are still supported for this user right now; otherwise it is replaced
/// by a "no answer" with the reason, and <see cref="PlanView.HasUnsupportedParts"/> asks the user to regenerate.
/// </summary>
public static class PlanPresenter
{
    public static PlanView Present(TrainingPlan plan, UserProfile profile, EvidenceContext evidence)
    {
        var days = plan.Days.Select(d => new PlanDayView(d.Index, d.Name, d.Exercises.Select(x =>
        {
            var checks = x.ClaimIds.Select(evidence.Check).ToList();
            var prescription = Recommendation<PrescriptionValues>.FromChecks(checks, () => (
                new PrescriptionValues(x.Sets, x.RepMin, x.RepMax, x.TargetRirMin, x.TargetRirMax, x.RestSeconds),
                Describe(x)));
            return new PlannedExerciseView(x.ExerciseId, x.ExerciseName, x.PrimaryMuscle, x.IsCompound, prescription);
        }).ToList())).ToList();

        var rationale = plan.StructureClaimIds
            .Select(id => evidence.Check(id))
            .Select(c => Recommendation<string>.FromChecks([c], () => (c.Claim!.Statement, c.Claim!.Statement)))
            .ToList();
        rationale.Add(DaysPerWeekAdvice(profile, evidence));

        var unsupported = days.Any(d => d.Exercises.Any(x => !x.Prescription.HasAnswer))
                          || rationale.Take(plan.StructureClaimIds.Count).Any(r => !r.HasAnswer);

        return new PlanView(plan.Id, plan.Version, plan.CreatedAtUtc, plan.SplitName, plan.Origin,
            plan.Warnings, rationale, days, unsupported);
    }

    /// <summary>Compares the chosen days per week with the cited range for the user's training status. Advisory only.</summary>
    public static Recommendation<string> DaysPerWeekAdvice(UserProfile profile, EvidenceContext evidence)
    {
        var check = evidence.Check(ClaimKeys.TrainingWeeklyDays);
        return Recommendation<string>.FromChecks([check], () =>
        {
            var level = profile.Experience.ToString().ToLowerInvariant();
            var min = (int)check.Param($"{level}Min");
            var max = (int)check.Param($"{level}Max");
            var fits = profile.DaysPerWeek >= min && profile.DaysPerWeek <= max;
            var text = $"For {level} lifters the cited guidance is {min}-{max} training days per week; you chose {profile.DaysPerWeek}."
                       + (fits ? "" : " Consider adjusting your days per week.");
            return (text, text);
        });
    }

    private static string Describe(PlannedExercise x)
    {
        var parts = new List<string> { $"{x.Sets} sets of {x.RepMin}-{x.RepMax} reps" };
        if (x.TargetRirMin is { } a && x.TargetRirMax is { } b) parts.Add($"stop {a}-{b} reps short of failure");
        if (x.RestSeconds is { } r) parts.Add($"rest about {r / 60.0:0.#} min between sets");
        return string.Join(", ", parts) + ".";
    }
}
