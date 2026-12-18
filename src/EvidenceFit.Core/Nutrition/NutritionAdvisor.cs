using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;

namespace EvidenceFit.Core.Nutrition;

/// <summary>A numeric target. <see cref="Min"/> or <see cref="Max"/> may be null for open-ended targets ("at least 7 h").</summary>
public sealed record Target(string Label, double? Min, double? Max, string Unit);

public sealed record GuidanceSection(string Title, IReadOnlyList<Recommendation<Target>> Items);

/// <summary>A dated bodyweight entry (MongoDB collection <c>bodyweight</c>).</summary>
public sealed class BodyweightEntry
{
    public string Id { get; set; } = Ids.New();
    public string UserId { get; set; } = "";
    public DateTime DateUtc { get; set; }
    public double WeightKg { get; set; }
}

public enum TrendStatus { BelowTarget, WithinTarget, AboveTarget }

public sealed record WeightTrend(double RatePctPerWeek, double RateKgPerWeek, TrendStatus Status, int EntriesUsed);

/// <summary>
/// Nutrition, recovery and supplement guidance. Pure; every number comes from an approved, trusted claim.
///
/// Note what is deliberately NOT here: an estimate of total daily calorie needs from "activity level".
/// The evidence base has no reviewed source for activity multipliers, so the app asks the user for their
/// observed maintenance intake instead and says so ("no answer") when it is missing.
/// </summary>
public static class NutritionAdvisor
{
    public static IReadOnlyList<GuidanceSection> Build(UserProfile p, EvidenceContext ev, DateTime nowUtc)
    {
        var bw = p.BodyweightKg;
        var building = p.Goal == PhysiqueGoal.BuildMuscle;

        // ---------- Energy ----------
        var energy = new List<Recommendation<Target>>();

        var ree = ev.Check(ClaimKeys.NutritionRestingEnergy);
        energy.Add(Recommendation<Target>.FromChecks([ree], () =>
        {
            var age = p.AgeYears(nowUtc);
            var kcal = 10 * bw + 6.25 * p.HeightCm - 5 * age + (p.Sex == Sex.Male ? 5 : -161);
            return (new Target("Resting energy expenditure (estimate)", Math.Round(kcal), Math.Round(kcal), "kcal/day"),
                "Energy your body uses at complete rest, from the Mifflin-St Jeor equation. This is NOT your daily calorie need.");
        }));

        if (building)
        {
            var build = ev.Check(ClaimKeys.NutritionEnergyBuild);
            energy.Add(p.MaintenanceCaloriesKcal is { } m
                ? Recommendation<Target>.FromChecks([build], () => (
                    new Target("Daily calories", Math.Round(m * (1 + build.Param("surplusPctMin") / 100)), Math.Round(m * (1 + build.Param("surplusPctMax") / 100)), "kcal/day"),
                    $"A {build.Param("surplusPctMin")}-{build.Param("surplusPctMax")}% surplus over your maintenance intake of {m:0} kcal."))
                : Recommendation<Target>.NoAnswer(
                    "Enter your maintenance calories (the daily intake at which your weight has been stable) in your profile. The app has no trusted source for estimating it from activity level.",
                    [build]));

            energy.Add(Recommendation<Target>.FromChecks([build], () => (
                new Target("Weekly bodyweight change", Math.Round(bw * build.Param("gainPctPerWeekMin") / 100, 2), Math.Round(bw * build.Param("gainPctPerWeekMax") / 100, 2), "kg/week"),
                $"Gain about {build.Param("gainPctPerWeekMin")}-{build.Param("gainPctPerWeekMax")}% of bodyweight per week."),
                p.Experience == Experience.Advanced
                    ? ["This range is for novice and intermediate lifters. For advanced lifters the source advises a more conservative surplus and rate of gain, without giving a specific figure."]
                    : null));
        }
        else
        {
            var cut = ev.Check(ClaimKeys.NutritionEnergyCut);
            energy.Add(Recommendation<Target>.NoAnswer(
                "The trusted sources give a rate of weight loss for fat-loss phases, not a calorie figure. Adjust intake until your weekly trend sits inside the range below.",
                [cut]));
            energy.Add(Recommendation<Target>.FromChecks([cut], () => (
                new Target("Weekly bodyweight change", -Math.Round(bw * cut.Param("lossPctPerWeekMax") / 100, 2), -Math.Round(bw * cut.Param("lossPctPerWeekMin") / 100, 2), "kg/week"),
                $"Lose about {cut.Param("lossPctPerWeekMin")}-{cut.Param("lossPctPerWeekMax")}% of bodyweight per week to help retain muscle.")));
        }

        // ---------- Macronutrients ----------
        var macros = new List<Recommendation<Target>>();
        var protein = ev.Check(building ? ClaimKeys.NutritionProteinBuild : ClaimKeys.NutritionProteinCut);
        macros.Add(Recommendation<Target>.FromChecks([protein], () => (
            new Target("Protein per day", Math.Round(bw * protein.Param("minGPerKg")), Math.Round(bw * protein.Param("maxGPerKg")), "g/day"),
            $"{protein.Param("minGPerKg")}-{protein.Param("maxGPerKg")} g per kg of bodyweight per day.")));

        var perMeal = ev.Check(building ? ClaimKeys.NutritionProteinPerMealBuild : ClaimKeys.NutritionProteinPerMealCut);
        macros.Add(Recommendation<Target>.FromChecks([perMeal], () => (
            new Target("Protein per meal", Math.Round(bw * perMeal.Param("minGPerKg")), Math.Round(bw * perMeal.Param("maxGPerKg")), "g/meal"),
            $"{perMeal.Param("minGPerKg")}-{perMeal.Param("maxGPerKg")} g/kg per meal across {perMeal.Param("mealsMin")}-{perMeal.Param("mealsMax")} meals a day.")));

        if (building)
        {
            var fat = ev.Check(ClaimKeys.NutritionFatBuild);
            macros.Add(Recommendation<Target>.FromChecks([fat], () => (
                new Target("Fat per day", Math.Round(bw * fat.Param("minGPerKg")), Math.Round(bw * fat.Param("maxGPerKg")), "g/day"),
                $"{fat.Param("minGPerKg")}-{fat.Param("maxGPerKg")} g per kg of bodyweight per day.")));

            var carb = ev.Check(ClaimKeys.NutritionCarbBuild);
            macros.Add(Recommendation<Target>.FromChecks([carb], () => (
                new Target("Carbohydrate per day (minimum)", Math.Round(bw * carb.Param("minGPerKgLow")), Math.Round(bw * carb.Param("minGPerKgHigh")), "g/day"),
                $"At least {carb.Param("minGPerKgLow")}-{carb.Param("minGPerKgHigh")} g/kg per day; the rest of your calories can come from carbohydrate.")));
        }
        else
        {
            var fat = ev.Check(ClaimKeys.NutritionFatCut);
            macros.Add(Recommendation<Target>.FromChecks([fat], () => (
                new Target("Fat", fat.Param("minPctKcal"), fat.Param("maxPctKcal"), "% of calories"),
                $"{fat.Param("minPctKcal")}-{fat.Param("maxPctKcal")}% of calories from fat; the remaining calories from carbohydrate.")));
        }

        // ---------- Recovery and supplements ----------
        var sleep = ev.Check(ClaimKeys.RecoverySleep);
        var recovery = new List<Recommendation<Target>>
        {
            Recommendation<Target>.FromChecks([sleep], () => (
                new Target("Sleep", sleep.Param("minHours"), null, "h/night"),
                $"Adults should regularly sleep at least {sleep.Param("minHours")} hours a night."))
        };

        var creatine = ev.Check(ClaimKeys.SupplementCreatine);
        var supplements = new List<Recommendation<Target>>
        {
            Recommendation<Target>.FromChecks([creatine], () => (
                new Target("Creatine monohydrate", creatine.Param("minGPerDay"), creatine.Param("maxGPerDay"), "g/day"),
                $"{creatine.Param("minGPerDay")}-{creatine.Param("maxGPerDay")} g/day of creatine monohydrate; long-term use has been studied as safe in healthy people."))
        };

        // ---------- Training habits: cited advice without numbers to fill in (Min and Max stay empty) ----------
        var warmUp = ev.Check(ClaimKeys.TrainingWarmUp);
        var cardio = ev.Check(ClaimKeys.TrainingConcurrentCardio);
        var aerobic = ev.Check(ClaimKeys.HealthAerobicActivity);
        var equipment = ev.Check(ClaimKeys.TrainingFreeWeightsMachines);
        var habits = new List<Recommendation<Target>>
        {
            Recommendation<Target>.FromChecks([warmUp], () => (
                new Target("Warm-up", null, null, ""),
                $"Warm up before lifting: warm-ups improved performance in most studies, with little evidence of harm. If you stretch, keep static stretches under {warmUp.Param("maxStaticStretchSeconds")} s per muscle and follow them with dynamic movement.")),
            Recommendation<Target>.FromChecks([cardio], () => (
                new Target("Cardio alongside lifting", null, null, ""),
                $"Cardio did not reduce muscle growth or maximal strength gains in the largest meta-analysis. It can reduce explosive strength gains when done in the same session; doing it at least {cardio.Param("minHoursApart")} hours apart avoided that. An older analysis linked frequent, long or running-based cardio to smaller gains.")),
            Recommendation<Target>.FromChecks([aerobic], () => (
                new Target("Aerobic activity for health", aerobic.Param("moderateMinMin"), aerobic.Param("moderateMaxMin"), "min/week, moderate"),
                $"The WHO recommends {aerobic.Param("moderateMinMin")}-{aerobic.Param("moderateMaxMin")} minutes of moderate or {aerobic.Param("vigorousMinMin")}-{aerobic.Param("vigorousMaxMin")} minutes of vigorous aerobic activity a week, alongside muscle strengthening. Some is better than none.")),
            Recommendation<Target>.FromChecks([equipment], () => (
                new Target("Free weights or machines", null, null, ""),
                "Muscle growth was the same with free weights and machines, so you can swap one for the other to suit your equipment or preference. Strength improves most on the kind of equipment you train with.")),
        };
        // Shown only from the age the studies covered. Below it, nothing is said (no claim covers younger lifters here).
        var older = ev.Check(ClaimKeys.TrainingOlderAdults);
        if (!older.IsSupported || p.AgeYears(nowUtc) >= older.Param("minAge"))
            habits.Add(Recommendation<Target>.FromChecks([older], () => (
                new Target("Lifting at 65 and over", null, null, ""),
                "Resistance training substantially improved strength in trials of healthy adults aged 65 and over. The NSCA position statement has specific guidance for frailty, sarcopenia and other chronic conditions.")));

        // Shown only to people who set their profile to female, the population the studies covered.
        var cycle = ev.Check(ClaimKeys.TrainingMenstrualCycle);
        if (p.Sex == Sex.Female)
            habits.Add(Recommendation<Target>.FromChecks([cycle], () => (
                new Target("Training across the menstrual cycle", null, null, ""),
                "Research has not found a reason for a general rule to change training by cycle phase: any drop in performance in the early follicular phase (around your period) was trivial. If you notice a pattern in how you feel or perform, adjust to it.")));

        return
        [
            new("Energy", energy),
            new("Macronutrients", macros),
            new("Recovery", recovery),
            new("Training habits", habits),
            new("Supplements", supplements),
        ];
    }

    /// <summary>
    /// Compares the last 7 days' average weight with the 7 days before, against the goal's cited weekly range.
    /// Needs at least 2 entries in each week; otherwise "no answer".
    /// </summary>
    public static Recommendation<WeightTrend> Trend(UserProfile p, IReadOnlyList<BodyweightEntry> entries, EvidenceContext ev)
    {
        var claim = ev.Check(p.Goal == PhysiqueGoal.BuildMuscle ? ClaimKeys.NutritionEnergyBuild : ClaimKeys.NutritionEnergyCut);
        if (!claim.IsSupported) return Recommendation<WeightTrend>.NoAnswer(claim.Reason ?? "Evidence unavailable.", [claim]);
        if (entries.Count == 0) return Recommendation<WeightTrend>.NoAnswer("Log your bodyweight on at least 2 days in each of the last two weeks to see your trend.", [claim]);

        var latest = entries.Max(e => e.DateUtc).Date;
        var thisWeek = entries.Where(e => e.DateUtc.Date > latest.AddDays(-7)).ToList();
        var lastWeek = entries.Where(e => e.DateUtc.Date <= latest.AddDays(-7) && e.DateUtc.Date > latest.AddDays(-14)).ToList();
        if (thisWeek.Count < 2 || lastWeek.Count < 2)
            return Recommendation<WeightTrend>.NoAnswer("Log your bodyweight on at least 2 days in each of the last two weeks to see your trend.", [claim]);

        var before = lastWeek.Average(e => e.WeightKg);
        var now = thisWeek.Average(e => e.WeightKg);
        var ratePct = (now - before) / before * 100;

        var (lo, hi) = p.Goal == PhysiqueGoal.BuildMuscle
            ? (claim.Param("gainPctPerWeekMin"), claim.Param("gainPctPerWeekMax"))
            : (-claim.Param("lossPctPerWeekMax"), -claim.Param("lossPctPerWeekMin"));

        var status = ratePct < lo ? TrendStatus.BelowTarget : ratePct > hi ? TrendStatus.AboveTarget : TrendStatus.WithinTarget;
        var advice = (p.Goal, status) switch
        {
            (_, TrendStatus.WithinTarget) => "You are inside the target range. Keep your intake as it is.",
            (PhysiqueGoal.BuildMuscle, TrendStatus.AboveTarget) => "You are gaining faster than the target range. Eat a little less.",
            (PhysiqueGoal.BuildMuscle, _) => "You are gaining slower than the target range. Eat a little more.",
            (_, TrendStatus.AboveTarget) => "You are losing slower than the target range (or gaining). Eat a little less.",
            _ => "You are losing faster than the target range. Eat a little more to help retain muscle.",
        };

        return Recommendation<WeightTrend>.Answer(
            new WeightTrend(Math.Round(ratePct, 2), Math.Round(now - before, 2), status, thisWeek.Count + lastWeek.Count),
            $"Change of {ratePct:0.##}%/week against a target of {lo:0.##} to {hi:0.##}%/week. {advice}",
            [claim]);
    }
}
