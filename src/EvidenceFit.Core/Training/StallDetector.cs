using System.Globalization;
using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Core.Training;

/// <summary>One logged session of one exercise, with its date. Newest first when passed to <see cref="StallDetector"/>.</summary>
public sealed record ExerciseSession(DateTime PerformedAtUtc, IReadOnlyList<SetLog> Sets);

/// <summary>The best set of a session: the heaviest load, and the most reps done at that load.</summary>
public sealed record TopSet(double WeightKg, int Reps)
{
    /// <summary>Heavier wins; at the same load, more reps wins. Nothing else (RIR, set count) counts as progress here.</summary>
    public bool Beats(TopSet other) => WeightKg > other.WeightKg + 1e-9 || (Math.Abs(WeightKg - other.WeightKg) < 1e-9 && Reps > other.Reps);

    public static TopSet? Of(IEnumerable<SetLog> sets)
    {
        var done = sets.Where(s => s.Reps > 0).ToList();
        if (done.Count == 0) return null;
        var load = done.Max(s => s.WeightKg);
        return new(load, done.Where(s => Math.Abs(s.WeightKg - load) < 1e-9).Max(s => s.Reps));
    }
}

/// <summary>What the stall check found. <see cref="SessionsWithoutProgress"/> counts the latest sessions that did not beat the earlier best.</summary>
public sealed record StallStatus(bool IsStalled, int SessionsWithoutProgress, TopSet? BestBefore);

/// <summary>A stall, with options the evidence supports. Alternatives are exercises the user could swap to.</summary>
public sealed record StallAdvice(int SessionsWithoutProgress, IReadOnlyList<string> Options, IReadOnlyList<Exercise> Alternatives);

/// <summary>
/// Detects an exercise that has stopped progressing, from the user's own logs, and turns that into cited
/// options. Pure and unit-tested.
///
/// Definition (an operational choice, labeled as such in the claim's ParameterNotes): an exercise is stalled
/// when each of its last <c>stallSessions</c> sessions failed to beat the best top set logged before them.
/// "Beat" means a heavier top set, or more reps at the same load. A deliberate lighter session therefore
/// counts as no progress, which is why the app only ever suggests options and never changes anything by itself.
/// </summary>
public static class StallDetector
{
    public static StallStatus Detect(IReadOnlyList<ExerciseSession> newestFirst, int stallSessions)
    {
        if (stallSessions < 1 || newestFirst.Count < stallSessions + 1) return new(false, 0, null);

        var recent = newestFirst.Take(stallSessions).Select(s => TopSet.Of(s.Sets)).ToList();
        var earlier = newestFirst.Skip(stallSessions).Select(s => TopSet.Of(s.Sets)).Where(t => t is not null).Cast<TopSet>().ToList();
        if (earlier.Count == 0 || recent.Any(t => t is null)) return new(false, 0, null);

        var bestBefore = earlier.Aggregate((a, b) => b.Beats(a) ? b : a);
        var stalled = recent.All(t => !t!.Beats(bestBefore));
        return new(stalled, stalled ? stallSessions : 0, bestBefore);
    }

    /// <summary>
    /// Cited options for a stalled exercise, or null when it is not stalled. Uses two claims: exercise variation
    /// (<see cref="ClaimKeys.ProgressionStallVariation"/>, which also supplies the threshold) and deloading
    /// (<see cref="ClaimKeys.RecoveryDeload"/>). Each option appears only if its claim is supported; with neither,
    /// the answer is "no answer" with the reason.
    /// </summary>
    public static Recommendation<StallAdvice>? Advise(
        Exercise? exercise, IReadOnlyList<ExerciseSession> newestFirst, UserProfile profile, IEnumerable<Exercise> catalog,
        IEnumerable<string> exercisesInPlan, EvidenceContext evidence)
    {
        var variation = evidence.Check(ClaimKeys.ProgressionStallVariation);
        // The threshold comes from the variation claim; without it the app does not even call something a stall.
        if (!variation.TryParam("stallSessions", out var n)) return null;

        var status = Detect(newestFirst, (int)n);
        if (!status.IsStalled) return null;

        var deload = evidence.Check(ClaimKeys.RecoveryDeload);
        var options = new List<string>();
        IReadOnlyList<Exercise> alternatives = [];

        if (variation.IsSupported && exercise is not null)
        {
            alternatives = Alternatives(exercise, profile, catalog, exercisesInPlan);
            options.Add(alternatives.Count > 0
                ? $"Swap {exercise.Name} for a different {exercise.PrimaryMuscle.ToString().ToLowerInvariant()} exercise, for example {string.Join(" or ", alternatives.Take(3).Select(a => a.Name))}. Keep the new one for a while: changing exercises too often may hold back gains."
                : $"A different {exercise.PrimaryMuscle.ToString().ToLowerInvariant()} exercise could help, but none other fits your equipment and exclusions.");
        }

        if (deload.IsSupported)
            options.Add("If you also feel unusually worn down, a lighter week is an option coaches use to manage fatigue. The evidence that it breaks a plateau is limited, and one trial saw smaller strength gains after a week off.");

        var checks = new[] { variation, deload };
        if (options.Count == 0)
            return Recommendation<StallAdvice>.NoAnswer(
                "This exercise has stopped progressing, but no trusted evidence currently supports a specific change.", checks);

        return Recommendation<StallAdvice>.Answer(
            new(status.SessionsWithoutProgress, options, alternatives),
            $"No progress in your last {status.SessionsWithoutProgress} sessions of this exercise (best before: {Fmt(status.BestBefore!, profile.Units)}).",
            checks.Where(c => c.IsSupported));
    }

    /// <summary>Same primary muscle and type (compound or isolation), usable with the user's equipment, not excluded, not already in the plan.</summary>
    public static IReadOnlyList<Exercise> Alternatives(Exercise exercise, UserProfile profile, IEnumerable<Exercise> catalog, IEnumerable<string> exercisesInPlan)
    {
        var inPlan = exercisesInPlan.ToHashSet();
        return catalog
            .Where(e => e.Id != exercise.Id && e.PrimaryMuscle == exercise.PrimaryMuscle && e.IsCompound == exercise.IsCompound)
            .Where(e => !inPlan.Contains(e.Id) && !profile.ExcludedExerciseIds.Contains(e.Id))
            .Where(e => e.Equipment.All(profile.AvailableEquipment.Contains))
            // Prefer a different setup (equipment), which is more likely to be a meaningfully different stimulus.
            .OrderBy(e => e.Equipment.OrderBy(x => x).SequenceEqual(exercise.Equipment.OrderBy(x => x)) ? 1 : 0)
            .ThenBy(e => e.Name)
            .ToList();
    }

    private static string Fmt(TopSet t, UnitSystem units)
    {
        if (t.WeightKg <= 0) return $"{t.Reps} reps";
        var w = units == UnitSystem.Kg ? $"{Math.Round(t.WeightKg, 2).ToString(CultureInfo.InvariantCulture)} kg"
            : $"{Math.Round(t.WeightKg / UserProfile.KgPerLb, 1).ToString(CultureInfo.InvariantCulture)} lb";
        return $"{w} x {t.Reps}";
    }
}
