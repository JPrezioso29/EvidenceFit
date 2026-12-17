using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Core.Tests;

public class StallDetectorTests
{
    private static readonly DateTime T0 = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Sessions given oldest first as (weight, reps); returned newest first like the store does.</summary>
    private static List<ExerciseSession> History(params (double W, int R)[] oldestFirst) =>
        oldestFirst.Select((s, i) => new ExerciseSession(T0.AddDays(3 * i), [new SetLog { WeightKg = s.W, Reps = s.R, Rir = 1 }, new SetLog { WeightKg = s.W, Reps = s.R - 1, Rir = 0 }]))
            .Reverse().ToList();

    private static readonly IReadOnlyDictionary<string, Exercise> Catalog = SeedExercises.All.ToDictionary(e => e.Id);

    [Fact]
    public void Three_sessions_without_beating_the_earlier_best_is_a_stall()
    {
        var s = StallDetector.Detect(History((80, 8), (80, 8), (80, 7), (80, 8)), 3);
        Assert.True(s.IsStalled);
        Assert.Equal(new TopSet(80, 8), s.BestBefore);
    }

    [Fact]
    public void One_more_rep_at_the_same_load_is_progress()
    {
        Assert.False(StallDetector.Detect(History((80, 8), (80, 8), (80, 9), (80, 8)), 3).IsStalled);
    }

    [Fact]
    public void A_heavier_top_set_is_progress_even_with_fewer_reps()
    {
        Assert.False(StallDetector.Detect(History((80, 8), (80, 8), (82.5, 6), (80, 8)), 3).IsStalled);
    }

    [Fact]
    public void Too_little_history_is_never_a_stall()
    {
        Assert.False(StallDetector.Detect(History((80, 8), (80, 8), (80, 8)), 3).IsStalled);
    }

    [Fact]
    public void Stall_advice_cites_both_claims_and_suggests_a_different_exercise_for_the_same_muscle()
    {
        var profile = TestData.Profile();
        var bench = Catalog["barbell-bench-press"];
        var rec = StallDetector.Advise(bench, History((80, 8), (80, 8), (80, 8), (80, 8)), profile, Catalog.Values, ["barbell-bench-press"], TestData.Context());

        Assert.NotNull(rec);
        Assert.True(rec!.HasAnswer);
        Assert.Equal(2, rec.Value!.Options.Count);
        Assert.All(rec.Value.Alternatives, a => Assert.Equal(Muscle.Chest, a.PrimaryMuscle));
        Assert.DoesNotContain(rec.Value.Alternatives, a => a.Id == "barbell-bench-press");
        Assert.Contains(rec.Citations, c => c.SourceId == SeedSources.KassianoVariation2022);
        Assert.Contains(rec.Citations, c => c.SourceId == SeedSources.ColemanDeload2024);
    }

    [Fact]
    public void Without_the_variation_claim_nothing_is_called_a_stall()
    {
        // The threshold itself comes from the claim: no trusted evidence, no stall label, no advice.
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.KassianoVariation2022));
        var rec = StallDetector.Advise(Catalog["barbell-bench-press"], History((80, 8), (80, 8), (80, 8), (80, 8)),
            TestData.Profile(), Catalog.Values, [], ctx);
        Assert.Null(rec);
    }

    [Fact]
    public void Blacklisting_the_deload_evidence_drops_only_the_deload_option()
    {
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.ColemanDeload2024), TestData.UserBlacklist(SeedSources.BellDeloadDelphi2023));
        var rec = StallDetector.Advise(Catalog["barbell-bench-press"], History((80, 8), (80, 8), (80, 8), (80, 8)),
            TestData.Profile(), Catalog.Values, [], ctx);
        Assert.True(rec!.HasAnswer);
        Assert.Single(rec.Value!.Options);
        Assert.DoesNotContain("lighter week", rec.Value.Options[0]);
    }

    [Fact]
    public void Alternatives_respect_equipment_and_exclusions()
    {
        var profile = TestData.Profile();
        profile.AvailableEquipment = [Equipment.Dumbbell, Equipment.Bench, Equipment.Bodyweight];
        profile.ExcludedExerciseIds = ["dumbbell-bench-press"];
        var alts = StallDetector.Alternatives(Catalog["barbell-bench-press"], profile, Catalog.Values, []);
        Assert.All(alts, a => Assert.True(a.Equipment.All(profile.AvailableEquipment.Contains)));
        Assert.DoesNotContain(alts, a => a.Id == "dumbbell-bench-press");
    }
}

public class ProgressSummaryTests
{
    private static readonly IReadOnlyDictionary<string, Exercise> Catalog = SeedExercises.All.ToDictionary(e => e.Id);

    private static WorkoutLog Log(DateTime at, string exerciseId, params (double W, int R)[] sets) => new()
    {
        PerformedAtUtc = at,
        Exercises = [new ExerciseLog { ExerciseId = exerciseId, Sets = sets.Select(s => new SetLog { WeightKg = s.W, Reps = s.R }).ToList() }],
    };

    [Fact]
    public void Points_hold_top_set_and_volume_and_weeks_count_sets_by_primary_muscle()
    {
        var mon = new DateTime(2026, 12, 7, 18, 0, 0, DateTimeKind.Utc); // a Monday
        var view = ProgressSummary.Build(
            [Log(mon, "barbell-bench-press", (60, 10), (70, 8), (70, 6)), Log(mon.AddDays(2), "barbell-bench-press", (72.5, 8), (72.5, 0)),
             Log(mon.AddDays(7), "barbell-bench-press", (75, 6))],
            Catalog, null);

        var bench = Assert.Single(view.Exercises);
        Assert.Equal(3, bench.Points.Count);
        Assert.Equal(70, bench.Points[0].TopWeightKg);
        Assert.Equal(8, bench.Points[0].TopReps);
        Assert.Equal(60 * 10 + 70 * 8 + 70 * 6, bench.Points[0].VolumeKg);
        Assert.Equal(1, bench.Points[1].Sets); // a 0-rep set is not a set

        Assert.Equal(2, view.Weeks.Count);
        Assert.Equal(new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc), view.Weeks[0].WeekStartUtc);
        Assert.Equal(4, view.Weeks[0].SetsByMuscle[Muscle.Chest]);
        Assert.Equal(1, view.Weeks[1].SetsByMuscle[Muscle.Chest]);
    }

    [Fact]
    public void Week_starts_on_monday()
    {
        Assert.Equal(new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc), ProgressSummary.WeekStart(new DateTime(2026, 12, 20, 23, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc), ProgressSummary.WeekStart(new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc)));
    }
}

public class ProfileCloneTests
{
    [Fact]
    public void Clone_copies_every_property()
    {
        // Fill every property with a non-default value, then compare each one after cloning. A property added to
        // UserProfile but forgotten in Clone would be silently reset by every plan adjustment (this happened once
        // with OwnerId, which locked the owner out of their profile).
        var p = TestData.Profile();
        p.OwnerId = "owner-1";
        p.MaintenanceCaloriesKcal = 2500;
        p.ExcludedExerciseIds = ["x"];
        p.EmphasizedMuscles = [Muscle.Biceps];
        var clone = AdjustmentEngine.Clone(p);
        foreach (var prop in typeof(UserProfile).GetProperties())
        {
            var a = prop.GetValue(p);
            var b = prop.GetValue(clone);
            if (a is System.Collections.IEnumerable ea && a is not string)
                Assert.Equal(ea.Cast<object>(), ((System.Collections.IEnumerable)b!).Cast<object>());
            else
                Assert.True(Equals(a, b), $"UserProfile.{prop.Name} is not copied by Clone.");
        }
    }
}
