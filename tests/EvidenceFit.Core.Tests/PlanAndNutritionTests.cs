using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Nutrition;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Core.Tests;

public class PlanGeneratorTests
{
    private static Dictionary<Muscle, int> WeeklySets(TrainingPlan plan) => plan.Days
        .SelectMany(d => d.Exercises)
        .GroupBy(x => x.PrimaryMuscle)
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Sets));

    [Theory]
    [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)]
    public void Every_muscle_gets_the_cited_weekly_volume_and_frequency(int days)
    {
        var result = PlanGenerator.Generate(TestData.Profile(days), TestData.Catalog, TestData.Context());
        Assert.True(result.Succeeded, result.NoPlanReason);
        var plan = result.Plan!;
        Assert.Equal(days, plan.Days.Count);

        foreach (var muscle in Enum.GetValues<Muscle>())
        {
            Assert.Equal(10, WeeklySets(plan)[muscle]);
            Assert.True(plan.Days.Count(d => d.Exercises.Any(x => x.PrimaryMuscle == muscle)) >= 2, $"{muscle} trained less than twice");
        }
    }

    [Fact]
    public void Leftover_sets_are_spread_so_full_body_days_are_balanced()
    {
        // 10 sets over 3 sessions leaves 1 leftover set per muscle; they must not all land on day A.
        var profile = TestData.Profile(3);
        profile.EmphasizedMuscles.Add(Muscle.Biceps);
        var plan = PlanGenerator.Generate(profile, TestData.Catalog, TestData.Context()).Plan!;

        var perDay = plan.Days.Select(d => d.Exercises.Sum(x => x.Sets)).ToList();
        Assert.True(perDay.Max() - perDay.Min() <= 2, $"Day totals: {string.Join("/", perDay)}");
        Assert.Equal(14, WeeklySets(plan)[Muscle.Biceps]);
        Assert.All(WeeklySets(plan).Where(kv => kv.Key != Muscle.Biceps), kv => Assert.Equal(10, kv.Value));
    }

    [Fact]
    public void Emphasized_muscle_gets_extra_sets()
    {
        var profile = TestData.Profile();
        profile.EmphasizedMuscles.Add(Muscle.Biceps);
        var plan = PlanGenerator.Generate(profile, TestData.Catalog, TestData.Context()).Plan!;
        Assert.Equal(14, WeeklySets(plan)[Muscle.Biceps]);
        Assert.Equal(10, WeeklySets(plan)[Muscle.Triceps]);
    }

    [Fact]
    public void Excluded_exercises_never_appear()
    {
        var profile = TestData.Profile();
        profile.ExcludedExerciseIds.Add("overhead-barbell-press");
        var plan = PlanGenerator.Generate(profile, TestData.Catalog, TestData.Context()).Plan!;
        Assert.DoesNotContain(plan.Days.SelectMany(d => d.Exercises), x => x.ExerciseId == "overhead-barbell-press");
        Assert.Equal(10, WeeklySets(plan)[Muscle.Shoulders]);
    }

    [Fact]
    public void Missing_equipment_produces_warnings_not_invented_exercises()
    {
        var profile = TestData.Profile();
        profile.AvailableEquipment = [Equipment.Bodyweight];
        var result = PlanGenerator.Generate(profile, TestData.Catalog, TestData.Context());
        Assert.True(result.Succeeded);
        Assert.All(result.Plan!.Days.SelectMany(d => d.Exercises),
            x => Assert.All(TestData.Catalog.First(e => e.Id == x.ExerciseId).Equipment, eq => Assert.Equal(Equipment.Bodyweight, eq)));
        Assert.Contains(result.Plan.Warnings, w => w.Contains("Biceps"));
    }

    [Fact]
    public void No_plan_when_a_required_claim_is_untrusted()
    {
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.SchoenfeldFrequency2016));
        var result = PlanGenerator.Generate(TestData.Profile(), TestData.Catalog, ctx);
        Assert.False(result.Succeeded);
        Assert.Contains(ClaimKeys.TrainingFrequency, result.NoPlanReason);
    }

    [Fact]
    public void Optional_parts_are_left_empty_when_their_evidence_is_untrusted()
    {
        // The proximity-to-failure claim cites three sources; blacklisting all three removes the RIR target only.
        var ctx = TestData.Context(
            TestData.UserBlacklist(SeedSources.RefaloFailure2023),
            TestData.UserBlacklist(SeedSources.HelmsRir2016),
            TestData.UserBlacklist(SeedSources.ZourdosRir2016));
        var plan = PlanGenerator.Generate(TestData.Profile(), TestData.Catalog, ctx).Plan!;
        Assert.All(plan.Days.SelectMany(d => d.Exercises), x => Assert.Null(x.TargetRirMin));
    }

    [Fact]
    public void Novices_use_the_novice_rep_range_and_multi_joint_exercises_come_first()
    {
        var plan = PlanGenerator.Generate(TestData.Profile(3, Experience.Novice), TestData.Catalog, TestData.Context()).Plan!;
        var all = plan.Days.SelectMany(d => d.Exercises).ToList();
        Assert.All(all, x => { Assert.Equal(8, x.RepMin); Assert.Equal(12, x.RepMax); });
        foreach (var day in plan.Days)
        {
            var firstIsolation = day.Exercises.FindIndex(x => !x.IsCompound);
            if (firstIsolation >= 0) Assert.DoesNotContain(day.Exercises.Skip(firstIsolation), x => x.IsCompound);
        }
    }

    [Fact]
    public void Presenter_hides_prescriptions_whose_evidence_was_blacklisted_after_generation()
    {
        var profile = TestData.Profile();
        var plan = PlanGenerator.Generate(profile, TestData.Catalog, TestData.Context()).Plan!;
        var later = TestData.Context(TestData.UserBlacklist(SeedSources.Acsm2009), TestData.UserBlacklist(SeedSources.SchoenfeldLoad2017));
        var view = PlanPresenter.Present(plan, profile, later);
        Assert.True(view.HasUnsupportedParts);
        Assert.All(view.Days.SelectMany(d => d.Exercises), x => Assert.False(x.Prescription.HasAnswer));
    }
}

public class NutritionAdvisorTests
{
    private static Recommendation<Target> Item(IReadOnlyList<GuidanceSection> s, string label) =>
        s.SelectMany(x => x.Items).First(i => i.Value?.Label == label || (i.Value is null && label == "Daily calories" && i.ClaimIds.Contains(ClaimKeys.NutritionEnergyBuild)));

    [Fact]
    public void Protein_for_an_80kg_lifter_building_muscle()
    {
        var s = NutritionAdvisor.Build(TestData.Profile(), TestData.Context(), DateTime.UtcNow);
        var protein = Item(s, "Protein per day").Value!;
        Assert.Equal(128, protein.Min);
        Assert.Equal(176, protein.Max);
    }

    [Fact]
    public void Resting_energy_uses_the_mifflin_equation()
    {
        var s = NutritionAdvisor.Build(TestData.Profile(), TestData.Context(), DateTime.UtcNow);
        // 10*80 + 6.25*180 - 5*30 + 5 = 1780
        Assert.Equal(1780, Item(s, "Resting energy expenditure (estimate)").Value!.Min);
    }

    [Fact]
    public void Calories_need_the_users_maintenance_intake()
    {
        var p = TestData.Profile();
        var without = NutritionAdvisor.Build(p, TestData.Context(), DateTime.UtcNow);
        Assert.Contains(without.SelectMany(x => x.Items), i => !i.HasAnswer && i.NoAnswerReason!.Contains("maintenance"));

        p.MaintenanceCaloriesKcal = 2500;
        var with = NutritionAdvisor.Build(p, TestData.Context(), DateTime.UtcNow);
        var kcal = Item(with, "Daily calories").Value!;
        Assert.Equal(2750, kcal.Min);
        Assert.Equal(3000, kcal.Max);
    }

    [Fact]
    public void Fat_loss_uses_higher_protein_and_gives_no_calorie_number()
    {
        var p = TestData.Profile();
        p.Goal = PhysiqueGoal.LoseFat;
        var s = NutritionAdvisor.Build(p, TestData.Context(), DateTime.UtcNow);
        var protein = Item(s, "Protein per day").Value!;
        Assert.Equal(184, protein.Min);
        Assert.Equal(248, protein.Max);
        Assert.DoesNotContain(s.SelectMany(x => x.Items), i => i.Value?.Label == "Daily calories");
    }

    [Fact]
    public void Training_habits_cite_warm_up_and_cardio_evidence_for_everyone()
    {
        var s = NutritionAdvisor.Build(TestData.Profile(), TestData.Context(), DateTime.UtcNow);
        var warmUp = Item(s, "Warm-up");
        Assert.Contains("60 s", warmUp.Summary);
        Assert.Contains(warmUp.Citations, c => c.SourceId == SeedSources.FradkinWarmUp2010);
        Assert.Contains("3 hours", Item(s, "Cardio alongside lifting").Summary);
    }

    [Theory]
    [InlineData(30, false)]
    [InlineData(64, false)]
    [InlineData(65, true)]
    [InlineData(80, true)]
    public void The_older_lifter_note_appears_from_the_age_the_studies_covered(int age, bool shown)
    {
        var p = TestData.Profile();
        var now = DateTime.UtcNow;
        p.BirthYear = now.Year - age;
        var s = NutritionAdvisor.Build(p, TestData.Context(), now);
        Assert.Equal(shown, s.SelectMany(x => x.Items).Any(i => i.Value?.Label == "Lifting at 65 and over"));
    }

    [Theory]
    [InlineData(Sex.Female, true)]
    [InlineData(Sex.Male, false)]
    public void The_menstrual_cycle_note_appears_only_for_female_profiles(Sex sex, bool shown)
    {
        var p = TestData.Profile();
        p.Sex = sex;
        var s = NutritionAdvisor.Build(p, TestData.Context(), DateTime.UtcNow);
        var item = s.SelectMany(x => x.Items).FirstOrDefault(i => i.Value?.Label == "Training across the menstrual cycle");
        Assert.Equal(shown, item is not null);
        if (item is not null) Assert.Contains(item.Citations, c => c.SourceId == SeedSources.McNultyMenstrual2020);
    }

    [Fact]
    public void Aerobic_activity_and_equipment_advice_cite_their_reviews()
    {
        var s = NutritionAdvisor.Build(TestData.Profile(), TestData.Context(), DateTime.UtcNow);
        var aerobic = Item(s, "Aerobic activity for health");
        Assert.Equal(150, aerobic.Value!.Min);
        Assert.Equal(300, aerobic.Value!.Max);
        Assert.Contains(aerobic.Citations, c => c.SourceId == SeedSources.Who2020);
        Assert.Contains(Item(s, "Free weights or machines").Citations, c => c.SourceId == SeedSources.HaugenFreeWeights2023);
    }

    [Fact]
    public void Every_item_either_cites_sources_or_explains_why_not()
    {
        var s = NutritionAdvisor.Build(TestData.Profile(), TestData.Context(), DateTime.UtcNow);
        Assert.All(s.SelectMany(x => x.Items), i => Assert.True(i.HasAnswer ? i.Citations.Count > 0 : i.NoAnswerReason is not null));
    }

    [Theory]
    [InlineData(80.0, 80.3, TrendStatus.WithinTarget)]   // +0.375%/week, inside 0.25-0.5
    [InlineData(80.0, 81.0, TrendStatus.AboveTarget)]    // +1.25%/week
    [InlineData(80.0, 80.0, TrendStatus.BelowTarget)]
    public void Trend_compares_weekly_change_with_the_cited_range(double lastWeek, double thisWeek, TrendStatus expected)
    {
        var today = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
        var entries = new List<BodyweightEntry>
        {
            new() { DateUtc = today.AddDays(-12), WeightKg = lastWeek },
            new() { DateUtc = today.AddDays(-9), WeightKg = lastWeek },
            new() { DateUtc = today.AddDays(-3), WeightKg = thisWeek },
            new() { DateUtc = today, WeightKg = thisWeek },
        };
        var r = NutritionAdvisor.Trend(TestData.Profile(), entries, TestData.Context());
        Assert.Equal(expected, r.Value!.Status);
    }

    [Fact]
    public void Trend_needs_two_weeks_of_data()
    {
        var r = NutritionAdvisor.Trend(TestData.Profile(), [new BodyweightEntry { DateUtc = DateTime.UtcNow, WeightKg = 80 }], TestData.Context());
        Assert.False(r.HasAnswer);
    }
}

public class AdjustmentEngineTests
{
    private static AdjustmentEngine.Result Apply(AdjustmentRequest r, EvidenceContext? ctx = null) =>
        AdjustmentEngine.Apply(TestData.Profile(), r, TestData.Catalog, ctx ?? TestData.Context());

    [Fact]
    public void Changing_days_updates_a_copy_not_the_original()
    {
        var original = TestData.Profile();
        var result = AdjustmentEngine.Apply(original, new AdjustmentRequest { Type = AdjustmentType.ChangeDaysPerWeek, DaysPerWeek = 6 }, TestData.Catalog, TestData.Context());
        Assert.Equal(6, result.UpdatedProfile!.DaysPerWeek);
        Assert.Equal(4, original.DaysPerWeek);
    }

    [Fact]
    public void Invalid_days_are_rejected()
    {
        Assert.NotNull(Apply(new AdjustmentRequest { Type = AdjustmentType.ChangeDaysPerWeek, DaysPerWeek = 7 }).Error);
    }

    [Fact]
    public void Notes_never_change_the_profile()
    {
        var r = Apply(new AdjustmentRequest { Type = AdjustmentType.Note, UserNote = "make it fun" });
        Assert.Null(r.UpdatedProfile);
        Assert.Null(r.Error);
    }

    [Fact]
    public void Emphasis_needs_trusted_volume_evidence()
    {
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.SchoenfeldVolume2017), TestData.UserBlacklist(SeedSources.Acsm2009));
        var r = Apply(new AdjustmentRequest { Type = AdjustmentType.EmphasizeMuscle, Muscle = Muscle.Biceps }, ctx);
        Assert.NotNull(r.Error);
    }
}

/// <summary>Guards the seed data: if someone edits it, these catch broken references and missing parameters.</summary>
public class SeedDataTests
{
    [Fact]
    public void Every_claim_key_the_engines_use_has_an_approved_seed_claim()
    {
        var keys = typeof(ClaimKeys).GetFields().Select(f => (string)f.GetValue(null)!).ToList();
        foreach (var key in keys)
            Assert.Contains(SeedClaims.All, c => c.Id == key && c.Status == ClaimStatus.Approved);
    }

    [Fact]
    public void Every_citation_points_at_a_verified_seed_source_with_a_locator()
    {
        var ids = SeedSources.All.ToDictionary(s => s.Id);
        foreach (var c in SeedClaims.All.SelectMany(c => c.Citations))
        {
            Assert.True(ids.ContainsKey(c.SourceId), c.SourceId);
            Assert.Equal(VerificationStatus.Verified, ids[c.SourceId].Verification);
            Assert.False(string.IsNullOrWhiteSpace(c.Locator));
        }
    }

    [Fact]
    public void Every_seed_source_is_cited_by_some_claim()
    {
        var cited = SeedClaims.All.SelectMany(c => c.Citations).Select(c => c.SourceId).ToHashSet();
        Assert.All(SeedSources.All, s => Assert.Contains(s.Id, cited));
    }

    [Fact]
    public void Exercise_ids_are_unique()
    {
        Assert.Equal(SeedExercises.All.Count, SeedExercises.All.Select(e => e.Id).Distinct().Count());
    }
}
