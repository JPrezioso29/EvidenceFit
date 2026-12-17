namespace EvidenceFit.Core.Training;

/// <summary>One session of one exercise on the progress chart.</summary>
/// <param name="VolumeKg">Sum of weight x reps over all sets (0 for body-weight-only sets).</param>
public sealed record ExercisePoint(DateTime PerformedAtUtc, double TopWeightKg, int TopReps, int Sets, double VolumeKg);

public sealed record ExerciseProgress(string ExerciseId, string ExerciseName, Muscle PrimaryMuscle, bool IsBodyweight, IReadOnlyList<ExercisePoint> Points);

/// <summary>Sets logged in one week (Monday to Sunday, UTC), by primary muscle.</summary>
public sealed record WeekSets(DateTime WeekStartUtc, IReadOnlyDictionary<Muscle, int> SetsByMuscle);

/// <param name="PlannedSetsByMuscle">Weekly sets the active plan prescribes per primary muscle (empty without a plan).</param>
public sealed record ProgressView(IReadOnlyList<ExerciseProgress> Exercises, IReadOnlyList<WeekSets> Weeks, IReadOnlyDictionary<Muscle, int> PlannedSetsByMuscle);

/// <summary>
/// Turns logged workouts into chart data. This is the user's own data, summarized by arithmetic only: it makes no
/// recommendation, so it needs no citation. Sets count toward the exercise's primary muscle only (secondary
/// muscles are not credited), and the same rule is used for the plan's numbers so the two are comparable.
/// </summary>
public static class ProgressSummary
{
    public static ProgressView Build(IEnumerable<WorkoutLog> logs, IReadOnlyDictionary<string, Exercise> catalog, TrainingPlan? activePlan)
    {
        var ordered = logs.OrderBy(l => l.PerformedAtUtc).ToList();

        var exercises = ordered
            .SelectMany(l => l.Exercises.Select(e => (l.PerformedAtUtc, Log: e)))
            .Where(x => catalog.ContainsKey(x.Log.ExerciseId))
            .GroupBy(x => x.Log.ExerciseId)
            .Select(g =>
            {
                var ex = catalog[g.Key];
                var points = g
                    .Select(x => (x.PerformedAtUtc, Top: TopSet.Of(x.Log.Sets), Sets: x.Log.Sets.Where(s => s.Reps > 0).ToList()))
                    .Where(x => x.Top is not null)
                    .Select(x => new ExercisePoint(x.PerformedAtUtc, x.Top!.WeightKg, x.Top.Reps, x.Sets.Count,
                        Math.Round(x.Sets.Sum(s => s.WeightKg * s.Reps), 1)))
                    .ToList();
                return new ExerciseProgress(ex.Id, ex.Name, ex.PrimaryMuscle, ex.IsBodyweight, points);
            })
            .Where(p => p.Points.Count > 0)
            .OrderByDescending(p => p.Points.Count).ThenBy(p => p.ExerciseName)
            .ToList();

        var weeks = ordered
            .GroupBy(l => WeekStart(l.PerformedAtUtc))
            .Select(g => new WeekSets(g.Key, g
                .SelectMany(l => l.Exercises)
                .Where(e => catalog.ContainsKey(e.ExerciseId))
                .GroupBy(e => catalog[e.ExerciseId].PrimaryMuscle)
                .ToDictionary(m => m.Key, m => m.Sum(e => e.Sets.Count(s => s.Reps > 0)))))
            .OrderBy(w => w.WeekStartUtc)
            .ToList();

        var planned = activePlan?.Days
            .SelectMany(d => d.Exercises)
            .Where(x => catalog.ContainsKey(x.ExerciseId))
            .GroupBy(x => catalog[x.ExerciseId].PrimaryMuscle)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Sets))
            ?? new Dictionary<Muscle, int>();

        return new(exercises, weeks, planned);
    }

    /// <summary>Monday 00:00 UTC of the week containing <paramref name="utc"/>.</summary>
    public static DateTime WeekStart(DateTime utc)
    {
        var d = DateTime.SpecifyKind(utc.Date, DateTimeKind.Utc);
        var offset = ((int)d.DayOfWeek + 6) % 7; // Monday = 0
        return d.AddDays(-offset);
    }
}
