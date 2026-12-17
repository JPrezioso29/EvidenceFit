using System.Globalization;
using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Core.Training;

public enum LoadDecisionKind { FirstSession, IncreaseLoad, AddReps, DecreaseLoad, HoldLoad }

/// <summary>What to do with the load next session, with a ready-to-read instruction.</summary>
public sealed record LoadDecision(LoadDecisionKind Kind, double? LoadKg, double? PreviousLoadKg, string Instruction);

/// <summary>
/// Turns the user's logged sets (weight, reps, reps-in-reserve) into the next session's load. Pure and unit-tested.
///
/// Decision table, evaluated in order, using the sets done at the session's main load:
/// <list type="number">
///   <item>No usable history: <b>FirstSession</b>. Pick a load that hits the rep range with the target RIR (initial-load claim).</item>
///   <item>Every set's <i>capacity</i> (reps + RIR) is at least the top of the range plus <c>repsOverTarget</c>:
///         <b>IncreaseLoad</b> by the smallest equipment step that is at least <c>minIncreasePct</c>; if even that step exceeds
///         <c>maxIncreasePct</c>, <b>HoldLoad</b> (ACSM 2009: 2-10% when the lifter exceeds the target by 1-2 reps; RIR from Zourdos 2016).</item>
///   <item>Any set fell below the bottom of the range at RIR 0 (true failure): <b>DecreaseLoad</b> within the autoregulation band (Helms 2016).</item>
///   <item>Otherwise: <b>AddReps</b>. Keep the load and add reps until the increase condition is met (same ACSM claim).</item>
/// </list>
/// A missing RIR is treated as 0 (failure). That is the conservative reading: it can never cause a load increase by itself.
/// </summary>
public static class ProgressionEngine
{
    public static Recommendation<LoadDecision> Next(
        PlannedExercise planned, Exercise? exercise, ExerciseLog? lastLog, double incrementKg, EvidenceContext evidence,
        UnitSystem units = UnitSystem.Kg)
    {
        string W(double kg) => units == UnitSystem.Kg ? $"{Kg(kg)} kg" : $"{Kg(Math.Round(kg / UserProfile.KgPerLb, 1))} lb";
        var sets = lastLog?.Sets.Where(s => s.Reps > 0).ToList() ?? [];

        if (sets.Count == 0)
            return FirstSession(planned, evidence);

        var baseLoad = MainLoad(sets);
        var working = sets.Where(s => s.WeightKg == baseLoad).ToList();
        var increase = evidence.Check(ClaimKeys.ProgressionLoadIncrease);
        if (!increase.IsSupported)
            return Recommendation<LoadDecision>.NoAnswer(increase.Reason ?? "Progression evidence unavailable.", [increase]);

        var over = increase.Param("repsOverTarget");
        var readyToIncrease = working.All(s => s.Reps + (s.Rir ?? 0) >= planned.RepMax + over);
        var lastReps = string.Join("/", working.Select(s => s.Reps));

        if (readyToIncrease)
        {
            if (baseLoad <= 0)
                return Recommendation<LoadDecision>.NoAnswer(
                    "You exceeded the rep range, but the cited 2-10% load rule cannot be applied to body-weight-only sets. Log any added weight to get a load recommendation.",
                    [increase]);

            var minPct = increase.Param("minIncreasePct");
            var maxPct = increase.Param("maxIncreasePct");
            var next = RoundUpToStep(baseLoad * (1 + minPct), incrementKg);
            var pct = (next - baseLoad) / baseLoad;

            if (pct > maxPct + 1e-9)
                return Recommendation<LoadDecision>.Answer(
                    new(LoadDecisionKind.HoldLoad, baseLoad, baseLoad,
                        $"Keep {W(baseLoad)}. Your smallest available step ({W(incrementKg)}) would be a {Pct(pct)} jump, above the cited {Pct(minPct)}-{Pct(maxPct)} range. If you have smaller plates or dumbbells, lower the increment in your profile."),
                    $"You beat the top of the range ({lastReps} reps), but the next load step is larger than the cited range allows.",
                    [increase]);

            return Recommendation<LoadDecision>.Answer(
                new(LoadDecisionKind.IncreaseLoad, next, baseLoad,
                    $"Increase to {W(next)} (+{Pct(pct)}) and aim for {planned.RepMin}-{planned.RepMax} reps."),
                $"Every set reached at least {planned.RepMax + over:0} reps of capacity (reps + reps in reserve), so the load goes up {Pct(pct)}, within the cited {Pct(minPct)}-{Pct(maxPct)} range.",
                [increase]);
        }

        var hitFailureBelowRange = working.Any(s => s.Reps < planned.RepMin && (s.Rir ?? 0) == 0);
        if (hitFailureBelowRange && baseLoad > 0)
        {
            var autoreg = evidence.Check(ClaimKeys.ProgressionAutoregulation);
            if (!autoreg.IsSupported)
                return Recommendation<LoadDecision>.NoAnswer(autoreg.Reason ?? "Load-reduction evidence unavailable.", [autoreg]);

            var minPct = autoreg.Param("minDecreasePct");
            var maxPct = autoreg.Param("maxDecreasePct");
            var next = RoundDownToStep(baseLoad * (1 - minPct), incrementKg);
            var pct = (baseLoad - next) / baseLoad;

            if (next <= 0 || pct > maxPct + 1e-9)
                return Recommendation<LoadDecision>.Answer(
                    new(LoadDecisionKind.HoldLoad, baseLoad, baseLoad,
                        $"Keep {W(baseLoad)} and aim for at least {planned.RepMin} reps. Your smallest step ({W(incrementKg)}) would cut the load by {Pct(pct)}, outside the {Pct(minPct)}-{Pct(maxPct)} band."),
                    $"A set reached failure below {planned.RepMin} reps ({lastReps}), but no reduction within the band is possible with your equipment.",
                    [autoreg]);

            return Recommendation<LoadDecision>.Answer(
                new(LoadDecisionKind.DecreaseLoad, next, baseLoad,
                    $"Reduce to {W(next)} (-{Pct(pct)}) so every set lands in {planned.RepMin}-{planned.RepMax} reps."),
                $"A set reached failure below the rep range ({lastReps} reps), so the load is matched to your current capacity.",
                [autoreg]);
        }

        return Recommendation<LoadDecision>.Answer(
            new(LoadDecisionKind.AddReps, baseLoad, baseLoad,
                $"Keep {W(baseLoad)} and try to add a rep to one or more sets (last time: {lastReps}). The load goes up once every set reaches {planned.RepMax + over:0} reps of capacity."),
            "You are inside the rep range, so progress by adding reps before adding load.",
            [increase]);
    }

    private static Recommendation<LoadDecision> FirstSession(PlannedExercise planned, EvidenceContext evidence)
    {
        var initial = evidence.Check(ClaimKeys.ProgressionInitialLoad);
        if (!initial.IsSupported)
            return Recommendation<LoadDecision>.NoAnswer(initial.Reason ?? "Starting-load evidence unavailable.", [initial]);

        var rirText = planned.TargetRirMin is { } a && planned.TargetRirMax is { } b
            ? $" while keeping {a}-{b} reps in reserve"
            : "";
        return Recommendation<LoadDecision>.Answer(
            new(LoadDecisionKind.FirstSession, null, null,
                $"No history yet. Pick a load you can lift for {planned.RepMin}-{planned.RepMax} reps{rirText}, then log reps and reps in reserve so the next session can adjust."),
            "The app does not guess your starting weight; it calibrates from what you log.",
            [initial]);
    }

    /// <summary>The load used for the most sets (ties: the heavier). Handles sessions with a warm-up or back-off set logged.</summary>
    internal static double MainLoad(IEnumerable<SetLog> sets) => sets
        .GroupBy(s => s.WeightKg)
        .OrderByDescending(g => g.Count())
        .ThenByDescending(g => g.Key)
        .First().Key;

    internal static double RoundUpToStep(double value, double step) =>
        Math.Round(Math.Ceiling(Math.Round(value / step, 6)) * step, 3);

    internal static double RoundDownToStep(double value, double step) =>
        Math.Round(Math.Floor(Math.Round(value / step, 6)) * step, 3);

    private static string Kg(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Pct(double v) => (v * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
}

