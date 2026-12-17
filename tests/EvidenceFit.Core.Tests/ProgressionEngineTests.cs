using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Core.Tests;

public class ProgressionEngineTests
{
    private static readonly PlannedExercise Bench = new() { ExerciseId = "barbell-bench-press", ExerciseName = "Bench", Sets = 3, RepMin = 6, RepMax = 10, TargetRirMin = 1, TargetRirMax = 3 };
    private static readonly Exercise BenchExercise = SeedExercises.All.First(e => e.Id == "barbell-bench-press");

    private static ExerciseLog Log(params (double Kg, int Reps, int? Rir)[] sets) =>
        new() { ExerciseId = "barbell-bench-press", Sets = sets.Select(s => new SetLog { WeightKg = s.Kg, Reps = s.Reps, Rir = s.Rir }).ToList() };

    private static Recommendation<LoadDecision> Next(ExerciseLog? log, double increment = 2.5, EvidenceContext? ctx = null, UnitSystem units = UnitSystem.Kg) =>
        ProgressionEngine.Next(Bench, BenchExercise, log, increment, ctx ?? TestData.Context(), units);

    [Fact]
    public void No_history_asks_the_user_to_calibrate_and_does_not_guess_a_weight()
    {
        var r = Next(null);
        Assert.True(r.HasAnswer);
        Assert.Equal(LoadDecisionKind.FirstSession, r.Value!.Kind);
        Assert.Null(r.Value.LoadKg);
    }

    [Fact]
    public void Exceeding_the_range_by_one_rep_increases_load_within_2_to_10_percent()
    {
        var r = Next(Log((100, 11, 0), (100, 11, 0), (100, 11, 0)));
        Assert.Equal(LoadDecisionKind.IncreaseLoad, r.Value!.Kind);
        Assert.Equal(102.5, r.Value.LoadKg);
        Assert.Contains(r.Citations, c => c.SourceId == SeedSources.Acsm2009);
    }

    [Fact]
    public void Reps_in_reserve_count_toward_capacity()
    {
        // 10 reps with 2 in reserve = capacity of 12, which is at least top of range (10) + 1.
        var r = Next(Log((100, 10, 2), (100, 10, 2), (100, 10, 1)));
        Assert.Equal(LoadDecisionKind.IncreaseLoad, r.Value!.Kind);
    }

    [Fact]
    public void Missing_reps_in_reserve_is_treated_as_failure()
    {
        var r = Next(Log((100, 10, null), (100, 10, null), (100, 10, null)));
        Assert.Equal(LoadDecisionKind.AddReps, r.Value!.Kind);
        Assert.Equal(100, r.Value.LoadKg);
    }

    [Fact]
    public void Inside_the_range_keeps_the_load_and_adds_reps()
    {
        var r = Next(Log((100, 8, 1), (100, 7, 1), (100, 7, 0)));
        Assert.Equal(LoadDecisionKind.AddReps, r.Value!.Kind);
    }

    [Fact]
    public void Failure_below_the_range_reduces_load()
    {
        var r = Next(Log((100, 6, 0), (100, 5, 0), (100, 4, 0)));
        Assert.Equal(LoadDecisionKind.DecreaseLoad, r.Value!.Kind);
        Assert.Equal(97.5, r.Value.LoadKg);
        Assert.Contains(r.Citations, c => c.SourceId == SeedSources.HelmsRir2016);
    }

    [Fact]
    public void A_step_larger_than_10_percent_holds_the_load()
    {
        // 10 kg dumbbells with 2 kg jumps = 20%, outside the cited 2-10% band.
        var r = Next(Log((10, 12, 0), (10, 12, 0), (10, 12, 0)), increment: 2);
        Assert.Equal(LoadDecisionKind.HoldLoad, r.Value!.Kind);
        Assert.Equal(10, r.Value.LoadKg);
    }

    [Fact]
    public void Body_weight_only_sets_get_no_percentage_advice()
    {
        var r = Next(Log((0, 15, 2), (0, 15, 2)));
        Assert.False(r.HasAnswer);
    }

    [Fact]
    public void Main_load_ignores_a_single_warm_up_set()
    {
        var r = Next(Log((60, 10, 5), (100, 11, 0), (100, 11, 0), (100, 11, 0)));
        Assert.Equal(LoadDecisionKind.IncreaseLoad, r.Value!.Kind);
        Assert.Equal(100, r.Value.PreviousLoadKg);
    }

    [Fact]
    public void Untrusted_progression_evidence_gives_no_answer()
    {
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.Acsm2009), TestData.UserBlacklist(SeedSources.ZourdosRir2016));
        var r = Next(Log((100, 11, 0), (100, 11, 0)), ctx: ctx);
        Assert.False(r.HasAnswer);
    }

    [Fact]
    public void Instructions_use_the_users_units()
    {
        var r = Next(Log((100, 11, 0), (100, 11, 0)), increment: 5 * UserProfile.KgPerLb, units: UnitSystem.Lb);
        Assert.Contains("lb", r.Value!.Instruction);
        Assert.DoesNotContain(" kg", r.Value.Instruction);
    }
}
