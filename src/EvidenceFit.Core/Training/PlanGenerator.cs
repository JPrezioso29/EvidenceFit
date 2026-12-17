using EvidenceFit.Core.Evidence;
using static EvidenceFit.Core.Training.Muscle;

namespace EvidenceFit.Core.Training;

/// <summary>Result of plan generation: either a plan, or the reason no plan could be produced.</summary>
public sealed record PlanResult(TrainingPlan? Plan, string? NoPlanReason, IReadOnlyList<EvidenceCheck> Checks)
{
    public bool Succeeded => Plan is not null;
}

/// <summary>
/// Builds a weekly hypertrophy plan from a profile. Pure: no I/O, deterministic, unit-tested.
///
/// How it works, step by step:
/// <list type="number">
///   <item>Check the three claims a plan cannot exist without (frequency, weekly volume, rep range). If any is untrusted: no plan.</item>
///   <item>Pick a split for the user's days per week so every muscle is trained at least the cited number of times a week.</item>
///   <item>Give each muscle its cited weekly set count (plus extra sets for muscles the user asked to emphasize), spread across the days that train it.</item>
///   <item>Choose exercises the user's equipment allows and they have not excluded, rotating variety across the week.</item>
///   <item>Attach rep range, reps-in-reserve and rest, each only when its own claim is trusted (otherwise left empty).</item>
///   <item>Order each day multi-joint before single-joint and large before small muscles, if that claim is trusted.</item>
/// </list>
/// </summary>
public static class PlanGenerator
{
    /// <summary>Muscles in "large to small" order, used when the exercise-order claim is trusted.</summary>
    private static readonly Muscle[] SizeOrder = [Quads, Hamstrings, Glutes, Back, Chest, Shoulders, Triceps, Biceps, Calves, Abs];

    private static readonly Muscle[] UpperBody = [Chest, Back, Shoulders, Biceps, Triceps];
    private static readonly Muscle[] LowerBody = [Quads, Hamstrings, Glutes, Calves, Abs];
    private static readonly Muscle[] FullBody = [.. UpperBody, .. LowerBody];
    private static readonly Muscle[] Push = [Chest, Shoulders, Triceps];
    private static readonly Muscle[] Pull = [Back, Biceps];

    /// <summary>
    /// Layout convention, not evidence: at most this many sets of one exercise in a session; more sets
    /// for a muscle are split across a second exercise. Changes variety, not the cited weekly volume.
    /// </summary>
    public const int MaxSetsPerExercise = 4;

    /// <summary>Threshold for an informational "long session" note. Arithmetic, not advice.</summary>
    public const int LongSessionSets = 30;

    public static (string Name, (string Day, Muscle[] Muscles)[] Days)? SplitFor(int daysPerWeek) => daysPerWeek switch
    {
        2 => ("Full body", [("Full body A", FullBody), ("Full body B", FullBody)]),
        3 => ("Full body", [("Full body A", FullBody), ("Full body B", FullBody), ("Full body C", FullBody)]),
        4 => ("Upper / lower", [("Upper A", UpperBody), ("Lower A", LowerBody), ("Upper B", UpperBody), ("Lower B", LowerBody)]),
        5 => ("Upper / lower + push / pull / legs", [("Upper", UpperBody), ("Lower", LowerBody), ("Push", Push), ("Pull", Pull), ("Legs", LowerBody)]),
        6 => ("Push / pull / legs", [("Push A", Push), ("Pull A", Pull), ("Legs A", LowerBody), ("Push B", Push), ("Pull B", Pull), ("Legs B", LowerBody)]),
        _ => null
    };

    public static PlanResult Generate(UserProfile profile, IReadOnlyList<Exercise> catalog, EvidenceContext evidence)
    {
        var frequency = evidence.Check(ClaimKeys.TrainingFrequency);
        var volume = evidence.Check(ClaimKeys.TrainingVolume);
        var repRange = evidence.Check(ClaimKeys.TrainingRepRange);
        var required = new[] { frequency, volume, repRange };

        var missing = required.FirstOrDefault(c => !c.IsSupported);
        if (missing is not null)
            return new(null, $"Cannot build a plan: {missing.Reason} (topic: {missing.ClaimId})", required);

        var split = SplitFor(profile.DaysPerWeek);
        if (split is null)
            return new(null, "Plans are available for 2 to 6 training days per week.", required);

        var proximity = evidence.Check(ClaimKeys.TrainingProximityToFailure);
        var rest = evidence.Check(ClaimKeys.TrainingRest);
        var restCompound = evidence.Check(ClaimKeys.TrainingRestTrainedCompound);
        var order = evidence.Check(ClaimKeys.TrainingExerciseOrder);

        var plan = new TrainingPlan
        {
            UserId = profile.Id,
            SplitName = split.Value.Name,
            StructureClaimIds = [frequency.ClaimId, volume.ClaimId],
        };
        if (order.IsSupported) plan.StructureClaimIds.Add(order.ClaimId);

        var days = split.Value.Days;
        var minSessions = frequency.Param("minSessionsPerMuscle");
        var weeklySets = (int)volume.Param("weeklySetsPerMuscle");
        var extraSets = volume.TryParam("emphasisExtraSets", out var e) ? (int)e : 0;

        // How many days train each muscle, and which occurrence each day is (for rotating exercise choice).
        var sessionsPerMuscle = FullBody.ToDictionary(m => m, m => days.Count(d => d.Muscles.Contains(m)));
        foreach (var (m, count) in sessionsPerMuscle)
            if (count < minSessions)
                plan.Warnings.Add($"{m} is trained {count}x/week, below the cited minimum of {minSessions}x.");

        int WeeklyTarget(Muscle m) => weeklySets + (profile.EmphasizedMuscles.Contains(m) ? extraSets : 0);

        // When a muscle's weekly sets do not divide evenly over its sessions, the leftover sets are dealt
        // round-robin: each muscle's leftovers start on the session after the previous muscle's ended. Without
        // this, every leftover set lands on the first day (10 sets over 3 days gave days of 40/30/30 sets).
        var leftoverStart = new Dictionary<Muscle, int>();
        var dealt = 0;
        foreach (var m in FullBody)
        {
            if (sessionsPerMuscle[m] == 0) continue;
            leftoverStart[m] = dealt % sessionsPerMuscle[m];
            dealt += WeeklyTarget(m) % sessionsPerMuscle[m];
        }

        var seenPerMuscle = FullBody.ToDictionary(m => m, _ => 0);
        var available = catalog
            .Where(x => x.Equipment.All(profile.AvailableEquipment.Contains))
            .Where(x => !profile.ExcludedExerciseIds.Contains(x.Id))
            .ToList();

        for (var dayIndex = 0; dayIndex < days.Length; dayIndex++)
        {
            var (dayName, muscles) = days[dayIndex];
            var day = new PlanDay { Index = dayIndex, Name = dayName };
            var usedToday = new HashSet<string>();

            foreach (var muscle in muscles)
            {
                var occurrence = seenPerMuscle[muscle]++;
                var sessions = sessionsPerMuscle[muscle];
                var rotated = (occurrence - leftoverStart[muscle] + sessions) % sessions;
                var setsToday = ShareOf(WeeklyTarget(muscle), sessions, rotated);
                if (setsToday <= 0) continue;

                var exerciseCount = (int)Math.Ceiling(setsToday / (double)MaxSetsPerExercise);
                var setSplit = SplitEvenly(setsToday, exerciseCount);

                for (var slot = 0; slot < exerciseCount; slot++)
                {
                    var exercise = PickExercise(available, muscle, slot, occurrence, usedToday);
                    if (exercise is null)
                    {
                        plan.Warnings.Add($"{dayName}: no available exercise for {muscle} with your equipment and exclusions ({setSplit[slot]} sets not planned).");
                        continue;
                    }
                    usedToday.Add(exercise.Id);
                    day.Exercises.Add(Prescribe(exercise, setSplit[slot], profile, repRange, volume, proximity, rest, restCompound));
                }
            }

            if (order.IsSupported)
                day.Exercises = day.Exercises
                    .OrderByDescending(x => x.IsCompound)
                    .ThenBy(x => Array.IndexOf(SizeOrder, x.PrimaryMuscle))
                    .ToList();

            var totalSets = day.Exercises.Sum(x => x.Sets);
            if (totalSets > LongSessionSets)
                plan.Warnings.Add($"{dayName} has {totalSets} working sets. More training days would spread the same weekly volume over shorter sessions.");

            plan.Days.Add(day);
        }

        var checks = new[] { frequency, volume, repRange, proximity, rest, restCompound, order };
        return new(plan, null, checks);
    }

    private static PlannedExercise Prescribe(Exercise exercise, int sets, UserProfile profile,
        EvidenceCheck repRange, EvidenceCheck volume, EvidenceCheck proximity, EvidenceCheck rest, EvidenceCheck restCompound)
    {
        var (min, max) = profile.Experience == Experience.Novice
            ? (repRange.Param("noviceMin"), repRange.Param("noviceMax"))
            : exercise.IsCompound
                ? (repRange.Param("compoundMin"), repRange.Param("compoundMax"))
                : (repRange.Param("isolationMin"), repRange.Param("isolationMax"));

        var planned = new PlannedExercise
        {
            ExerciseId = exercise.Id,
            ExerciseName = exercise.Name,
            PrimaryMuscle = exercise.PrimaryMuscle,
            IsCompound = exercise.IsCompound,
            Sets = sets,
            RepMin = (int)min,
            RepMax = (int)max,
            ClaimIds = [repRange.ClaimId, volume.ClaimId],
        };

        if (proximity.TryParam("targetRirMin", out var rirMin) && proximity.TryParam("targetRirMax", out var rirMax))
        {
            planned.TargetRirMin = (int)rirMin;
            planned.TargetRirMax = (int)rirMax;
            planned.ClaimIds.Add(proximity.ClaimId);
        }

        // Trained lifters on multi-joint lifts: longer rest (separate claim). Everyone else: general hypertrophy rest.
        var restClaim = profile.Experience != Experience.Novice && exercise.IsCompound && restCompound.IsSupported ? restCompound : rest;
        if (restClaim.TryParam("restSeconds", out var restSeconds))
        {
            planned.RestSeconds = (int)restSeconds;
            planned.ClaimIds.Add(restClaim.ClaimId);
        }

        return planned;
    }

    /// <summary>Share of <paramref name="total"/> for the n-th of <paramref name="parts"/> sessions; earlier sessions get the remainder.</summary>
    internal static int ShareOf(int total, int parts, int index) =>
        parts <= 0 ? 0 : total / parts + (index < total % parts ? 1 : 0);

    internal static int[] SplitEvenly(int total, int parts) =>
        Enumerable.Range(0, parts).Select(i => ShareOf(total, parts, i)).ToArray();

    /// <summary>
    /// First slot prefers a multi-joint exercise, second a single-joint one; each occurrence of the muscle in
    /// the week rotates to the next candidate so the week has variety. Deterministic (sorted by id).
    /// </summary>
    private static Exercise? PickExercise(List<Exercise> available, Muscle muscle, int slot, int occurrence, HashSet<string> usedToday)
    {
        var candidates = available.Where(x => x.PrimaryMuscle == muscle && !usedToday.Contains(x.Id)).OrderBy(x => x.Id).ToList();
        if (candidates.Count == 0) return null;

        var preferred = candidates.Where(x => x.IsCompound == (slot == 0)).ToList();
        var pool = preferred.Count > 0 ? preferred : candidates;
        return pool[occurrence % pool.Count];
    }
}
