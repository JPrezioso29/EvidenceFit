using EvidenceFit.Core.Evidence;
using static EvidenceFit.Infrastructure.Seed.SeedSources;

namespace EvidenceFit.Infrastructure.Seed;

/// <summary>
/// The starting claims. Rules for writing a claim (also in docs/EVIDENCE-POLICY.md):
/// <list type="bullet">
///   <item><see cref="Claim.Statement"/> paraphrases only what the cited source says; no verbatim copying.</item>
///   <item>Every number in <see cref="Claim.Parameters"/> is stated by a source, OR is explained in
///         <see cref="Claim.ParameterNotes"/> as an operational choice within what the sources support.</item>
///   <item>Each citation names where the support is (<see cref="ClaimCitation.Locator"/>).</item>
/// </list>
/// Claims with ParameterNotes rest on operational choices; the Developer page lists them first, for a development
/// session to revisit (no human reviews them, ADR-019).
/// </summary>
public static class SeedClaims
{
    // Honest attribution: the seed claims were written and checked against PubMed abstracts by an AI (Claude), not by a human expert (ADR-019).
    private const string Reviewer = "seed (written by Claude, an AI, from PubMed abstracts 2026-12-16)";

    /// <summary>
    /// PubMed queries the daily check uses to list newer reviews per claim (ADR-016). Exact phrases in the title or
    /// abstract ([tiab]), because plain words are matched loosely by PubMed. The search adds the filter for reviews
    /// and guidelines added to PubMed after the claim's last review.
    /// Claims that share a topic share a query. Declared before <see cref="All"/> because static fields initialise in order.
    /// </summary>
    private static readonly Dictionary<string, string> SearchTerms = new()
    {
        [ClaimKeys.TrainingFrequency] = "\"training frequency\"[tiab] AND \"hypertrophy\"[tiab]",
        [ClaimKeys.TrainingWeeklyDays] = "\"training frequency\"[tiab] AND \"hypertrophy\"[tiab]",
        [ClaimKeys.TrainingVolume] = "\"training volume\"[tiab] AND \"hypertrophy\"[tiab]",
        [ClaimKeys.TrainingRepRange] = "\"resistance training\"[tiab] AND \"load\"[tiab] AND \"hypertrophy\"[tiab]",
        [ClaimKeys.TrainingProximityToFailure] = "\"failure\"[tiab] AND \"resistance training\"[tiab] AND \"hypertrophy\"[tiab]",
        [ClaimKeys.TrainingRest] = "\"rest interval\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.TrainingRestTrainedCompound] = "\"rest interval\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.TrainingExerciseOrder] = "\"exercise order\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.ProgressionLoadIncrease] = "\"progressive overload\"[tiab]",
        [ClaimKeys.ProgressionAutoregulation] = "\"autoregulation\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.ProgressionInitialLoad] = "\"load prescription\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.ProgressionStallVariation] = "\"exercise variation\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.NutritionRestingEnergy] = "\"resting energy expenditure\"[tiab] AND \"prediction equation\"[tiab]",
        [ClaimKeys.NutritionEnergyBuild] = "\"energy surplus\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.NutritionEnergyCut] = "\"energy deficit\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.NutritionProteinBuild] = "\"protein intake\"[tiab] AND \"resistance training\"[tiab] AND \"muscle mass\"[tiab]",
        [ClaimKeys.NutritionProteinCut] = "\"protein intake\"[tiab] AND \"energy deficit\"[tiab]",
        [ClaimKeys.NutritionProteinPerMealBuild] = "\"protein distribution\"[tiab] AND \"muscle protein synthesis\"[tiab]",
        [ClaimKeys.NutritionProteinPerMealCut] = "\"protein distribution\"[tiab] AND \"muscle protein synthesis\"[tiab]",
        [ClaimKeys.NutritionFatBuild] = "\"dietary fat\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.NutritionFatCut] = "\"dietary fat\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.NutritionCarbBuild] = "\"carbohydrate intake\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.RecoverySleep] = "\"sleep\"[tiab] AND \"resistance training\"[tiab] AND \"recovery\"[tiab]",
        [ClaimKeys.RecoveryDeload] = "\"deload\"[tiab]",
        [ClaimKeys.TrainingWarmUp] = "\"warm-up\"[tiab] AND \"performance\"[tiab]",
        [ClaimKeys.TrainingConcurrentCardio] = "\"concurrent training\"[tiab]",
        [ClaimKeys.TrainingOlderAdults] = "\"resistance training\"[tiab] AND \"older adults\"[tiab]",
        [ClaimKeys.SupplementCreatine] = "\"creatine\"[tiab] AND \"resistance training\"[tiab]",
        [ClaimKeys.TrainingMenstrualCycle] = "\"menstrual cycle\"[tiab] AND (\"resistance training\"[tiab] OR \"exercise performance\"[tiab])",
        [ClaimKeys.TrainingFreeWeightsMachines] = "\"free weight\"[tiab] AND \"machine\"[tiab]",
        [ClaimKeys.HealthAerobicActivity] = "\"physical activity\"[tiab] AND \"guidelines\"[tiab] AND \"adults\"[tiab]",
    };

    public static IReadOnlyList<Claim> All { get; } =
    [
        // ---------------- Training structure ----------------
        C(ClaimKeys.TrainingFrequency, ClaimTopic.Training,
            "When weekly volume was equal, training each muscle group twice a week produced more hypertrophy than once a week. Whether three times beats twice is unresolved.",
            new() { ["minSessionsPerMuscle"] = 2 },
            null,
            (SchoenfeldFrequency2016, "Abstract, Conclusions")),

        C(ClaimKeys.TrainingWeeklyDays, ClaimTopic.Training,
            "ACSM recommends 2-3 training days per week for novices, 3-4 for intermediate and 4-5 for advanced lifters, with similar frequencies for hypertrophy training.",
            new() { ["noviceMin"] = 2, ["noviceMax"] = 3, ["intermediateMin"] = 3, ["intermediateMax"] = 4, ["advancedMin"] = 4, ["advancedMax"] = 5 },
            null,
            (Acsm2009, "Abstract (training frequency)")),

        C(ClaimKeys.TrainingVolume, ClaimTopic.Training,
            "Muscle growth increases with weekly training volume in a graded dose-response; the highest category analyzed was 10 or more sets per muscle per week. ACSM recommends higher-volume, multiple-set programs to maximize hypertrophy.",
            new() { ["weeklySetsPerMuscle"] = 10, ["emphasisExtraSets"] = 4 },
            "10 weekly sets matches the highest volume category (10+ sets per muscle per week) in Schoenfeld et al. 2017. " +
            "The +4 sets for a muscle the user asks to emphasize is an app operational choice: the meta-analysis supports it directionally " +
            "(each additional weekly set was associated with a larger gain) but does not state this figure.",
            (SchoenfeldVolume2017, "Abstract, Results and conclusion"),
            (Acsm2009, "Abstract (hypertrophy training)")),

        C(ClaimKeys.TrainingRepRange, ClaimTopic.Training,
            "ACSM recommends loads of 8-12 repetition maximum (RM) for novices and, for hypertrophy in trained lifters, 1-12 RM with emphasis on 6-12 RM. A meta-analysis found hypertrophy was similar across low and high loads when sets were taken to failure.",
            new() { ["noviceMin"] = 8, ["noviceMax"] = 12, ["compoundMin"] = 6, ["compoundMax"] = 10, ["isolationMin"] = 8, ["isolationMax"] = 12 },
            "The novice range (8-12) is stated directly by ACSM. For trained lifters the app splits ACSM's 6-12 RM emphasis zone into 6-10 reps " +
            "for multi-joint and 8-12 for single-joint exercises; that split is an app convention. Schoenfeld et al. 2017 indicate the exact choice " +
            "within the range matters little for hypertrophy.",
            (Acsm2009, "Abstract (loading)"),
            (SchoenfeldLoad2017, "Abstract, conclusion")),

        C(ClaimKeys.TrainingProximityToFailure, ClaimTopic.Training,
            "A 2023 meta-analysis found no evidence that training to momentary muscular failure is better for hypertrophy than stopping short of failure. Repetitions-in-reserve (RIR) ratings are a practical way to regulate how close to failure each set is taken.",
            new() { ["targetRirMin"] = 1, ["targetRirMax"] = 3 },
            "The 1-3 RIR band is the app's operational definition of 'close to, but not at, failure'. The cited sources support not requiring " +
            "failure and using RIR to regulate effort; they do not state this exact band.",
            (RefaloFailure2023, "Abstract, Conclusion"),
            (HelmsRir2016, "Abstract"),
            (ZourdosRir2016, "Abstract, conclusion")),

        C(ClaimKeys.TrainingRest, ClaimTopic.Training,
            "For hypertrophy training, ACSM recommends rest periods of 1-2 minutes between sets.",
            new() { ["restSeconds"] = 90 },
            "90 seconds is the midpoint of ACSM's 1-2 minute range.",
            (Acsm2009, "Abstract (hypertrophy training)")),

        C(ClaimKeys.TrainingRestTrainedCompound, ClaimTopic.Training,
            "In resistance-trained men, 3-minute rest intervals produced greater strength and muscle thickness gains than 1-minute intervals over 8 weeks. ACSM recommends 3-5 minute rests for heavy loading in intermediate and advanced lifters.",
            new() { ["restSeconds"] = 180 },
            "Applied by the app to multi-joint exercises for intermediate and advanced lifters. The trial studied young trained men; applying it " +
            "to other groups is an extrapolation.",
            (SchoenfeldRest2016, "Abstract"),
            (Acsm2009, "Abstract (intermediate to advanced training)")),

        C(ClaimKeys.TrainingExerciseOrder, ClaimTopic.Training,
            "ACSM recommends ordering exercises large muscle groups before small ones and multiple-joint exercises before single-joint ones.",
            new(),
            null,
            (Acsm2009, "Abstract (exercise sequencing)")),

        // ---------------- Progression ----------------
        C(ClaimKeys.ProgressionLoadIncrease, ClaimTopic.Progression,
            "When training at a given repetition-maximum load, ACSM recommends increasing the load by 2-10% once the lifter can perform the current load for one to two repetitions over the desired number. RIR ratings estimate how many more repetitions were possible (RPE 10 = 0 RIR, RPE 9 = 1 RIR).",
            new() { ["repsOverTarget"] = 1, ["minIncreasePct"] = 0.02, ["maxIncreasePct"] = 0.10 },
            "The app counts reps performed plus reported RIR as the repetitions the lifter 'can perform', so stopping short of failure still " +
            "triggers progression. It uses the smallest equipment step that is at least 2%, and holds the load if that step is above 10%.",
            (Acsm2009, "Abstract (progression)"),
            (ZourdosRir2016, "Abstract, methods and conclusion")),

        C(ClaimKeys.ProgressionAutoregulation, ClaimTopic.Progression,
            "An RIR-based effort scale lets loads be adjusted to match the lifter's current capability from set to set.",
            new() { ["minDecreasePct"] = 0.02, ["maxDecreasePct"] = 0.10 },
            "The source supports adjusting load to current capability but gives no percentage. The app reuses ACSM's 2-10% band for reductions; " +
            "this is an operational choice no human has confirmed; setting the claim to Draft removes it (the app then gives no load reduction advice).",
            (HelmsRir2016, "Abstract")),

        C(ClaimKeys.ProgressionInitialLoad, ClaimTopic.Progression,
            "An RIR-based effort scale can set and regulate daily training loads from the lifter's own performance instead of prescribing loads in advance.",
            new(),
            null,
            (HelmsRir2016, "Abstract"),
            (ZourdosRir2016, "Abstract, conclusion")),

        // ---------------- Nutrition ----------------
        C(ClaimKeys.NutritionRestingEnergy, ClaimTopic.Nutrition,
            "Mifflin-St Jeor equation, derived from 498 healthy adults: resting energy expenditure (kcal/day) = 10 x weight (kg) + 6.25 x height (cm) - 5 x age (years) + 5 for men, or - 161 for women.",
            new(),
            null,
            (Mifflin1990, "Abstract")),

        C(ClaimKeys.NutritionEnergyBuild, ClaimTopic.Nutrition,
            "For natural bodybuilders in the off-season, a review recommends a ~10-20% calorie surplus targeting weight gain of ~0.25-0.5% of bodyweight per week for novice and intermediate lifters, and a more conservative surplus for advanced lifters.",
            new() { ["surplusPctMin"] = 10, ["surplusPctMax"] = 20, ["gainPctPerWeekMin"] = 0.25, ["gainPctPerWeekMax"] = 0.5 },
            null,
            (IrakiOffseason2019, "Abstract")),

        C(ClaimKeys.NutritionEnergyCut, ClaimTopic.Nutrition,
            "For natural bodybuilding contest preparation, a review recommends setting calories to produce bodyweight losses of about 0.5-1% per week to maximize muscle retention.",
            new() { ["lossPctPerWeekMin"] = 0.5, ["lossPctPerWeekMax"] = 1.0 },
            null,
            (HelmsContestPrep2014, "Abstract")),

        C(ClaimKeys.NutritionProteinBuild, ClaimTopic.Nutrition,
            "A meta-analysis of 49 trials found protein intakes above about 1.6 g/kg/day gave no further resistance-training gains in fat-free mass. An off-season bodybuilding review recommends 1.6-2.2 g/kg/day.",
            new() { ["minGPerKg"] = 1.6, ["maxGPerKg"] = 2.2 },
            "1.6 is the Morton et al. 2018 breakpoint; 2.2 is the upper end recommended by Iraki et al. 2019.",
            (MortonProtein2018, "Abstract, Results and Conclusion"),
            (IrakiOffseason2019, "Abstract")),

        C(ClaimKeys.NutritionProteinCut, ClaimTopic.Nutrition,
            "The ISSN position stand states that 2.3-3.1 g/kg/day of protein may be needed to maximize lean mass retention in resistance-trained people during calorie deficits.",
            new() { ["minGPerKg"] = 2.3, ["maxGPerKg"] = 3.1 },
            null,
            (IssnProtein2017, "Abstract, position statements")),

        C(ClaimKeys.NutritionProteinPerMealBuild, ClaimTopic.Nutrition,
            "An off-season bodybuilding review recommends 0.40-0.55 g/kg of protein per meal, spread evenly over 3-6 meals including within 1-2 hours before and after training.",
            new() { ["minGPerKg"] = 0.40, ["maxGPerKg"] = 0.55, ["mealsMin"] = 3, ["mealsMax"] = 6 },
            null,
            (IrakiOffseason2019, "Abstract")),

        C(ClaimKeys.NutritionProteinPerMealCut, ClaimTopic.Nutrition,
            "A contest-preparation review recommends three to six meals a day, with the meals before and after resistance training containing 0.4-0.5 g/kg of protein.",
            new() { ["minGPerKg"] = 0.4, ["maxGPerKg"] = 0.5, ["mealsMin"] = 3, ["mealsMax"] = 6 },
            "The source gives this amount for the meals before and after training; the app shows it as a per-meal guide.",
            (HelmsContestPrep2014, "Abstract")),

        C(ClaimKeys.NutritionFatBuild, ClaimTopic.Nutrition,
            "An off-season bodybuilding review recommends a moderate fat intake of 0.5-1.5 g/kg/day.",
            new() { ["minGPerKg"] = 0.5, ["maxGPerKg"] = 1.5 },
            null,
            (IrakiOffseason2019, "Abstract")),

        C(ClaimKeys.NutritionFatCut, ClaimTopic.Nutrition,
            "A contest-preparation review recommends 15-30% of calories from fat, with the remaining calories from carbohydrate.",
            new() { ["minPctKcal"] = 15, ["maxPctKcal"] = 30 },
            null,
            (HelmsContestPrep2014, "Abstract")),

        C(ClaimKeys.NutritionCarbBuild, ClaimTopic.Nutrition,
            "An off-season bodybuilding review recommends getting the remaining calories from carbohydrate, with at least 3-5 g/kg/day to support resistance training.",
            new() { ["minGPerKgLow"] = 3, ["minGPerKgHigh"] = 5 },
            null,
            (IrakiOffseason2019, "Abstract")),

        C(ClaimKeys.ProgressionStallVariation, ClaimTopic.Progression,
            "A systematic review of 8 studies (241 young men) found that some systematic variation in exercise selection can enhance regional muscle growth and dynamic strength, while excessive, random rotation of exercises, or swapping to exercises that give a redundant stimulus, may hinder gains.",
            new() { ["stallSessions"] = 3 },
            "Calling an exercise stalled after 3 sessions without a heavier top set or more reps at the same load is this app's operational choice; the review does not define a plateau. The app only suggests a swap (never makes one), prefers alternatives with different equipment for the same muscle, and warns against changing often. All studies in the review were in young men.",
            (KassianoVariation2022, "Abstract")),

        // ---------------- Recovery and supplements ----------------
        C(ClaimKeys.RecoverySleep, ClaimTopic.Recovery,
            "The American Academy of Sleep Medicine and Sleep Research Society recommend that adults sleep 7 or more hours per night on a regular basis to promote optimal health.",
            new() { ["minHours"] = 7 },
            null,
            (WatsonSleep2015, "Recommendation statement (full text; the PubMed abstract only summarizes the process)")),

        C(ClaimKeys.RecoveryDeload, ClaimTopic.Recovery,
            "Deloading is a period of reduced training stress designed to reduce fatigue and promote recovery; this definition and its use come from an international consensus of strength and physique coaches (expert opinion). In one randomized trial in trained young adults, a one-week break midway through a 9-week program did not change lower-body muscle growth, but lower-body strength improved less than with continuous training. Evidence that a deload breaks a plateau is limited.",
            new(),
            "The app only mentions a lighter week as an option for a stalled exercise and gives no deload prescription, because the cited evidence does not support specific numbers.",
            (BellDeloadDelphi2023, "Abstract, Conclusions (consensus definition)"),
            (ColemanDeload2024, "Abstract, Results and Conclusion")),

        C(ClaimKeys.TrainingWarmUp, ClaimTopic.Training,
            "In a meta-analysis of 32 high-quality studies, warming up improved performance in 79% of the measures examined, with little evidence that warming up is harmful. A systematic review of stretching found that static stretches held under 60 seconds per muscle group had trivial effects on performance (about -1%), while 60 seconds or more reduced performance more (about -5%), and recommended stretching within a warm-up that includes dynamic activity afterwards.",
            new() { ["maxStaticStretchSeconds"] = 60 },
            "60 s is the threshold the stretching review used to split its dose-response analysis, not a tested optimum.",
            (FradkinWarmUp2010, "Abstract"),
            (BehmStretching2016, "Abstract")),

        C(ClaimKeys.TrainingConcurrentCardio, ClaimTopic.Training,
            "A meta-analysis of 43 studies in healthy adults found that adding aerobic training to strength training did not reduce gains in muscle size or maximal strength, whether the aerobic training was running or cycling and regardless of frequency, training status or age. Gains in explosive strength were smaller, mainly when both were done in the same session rather than at least 3 hours apart. An earlier meta-analysis of 21 studies found that running, but not cycling, reduced hypertrophy and strength gains, and that more frequent and longer endurance training was associated with smaller gains.",
            new() { ["minHoursApart"] = 3 },
            "3 hours is the separation the 2022 meta-analysis compared with same-session training, not a tested optimum. The two meta-analyses disagree on running; the newer and larger one found no difference by type.",
            (SchumannConcurrent2022, "Abstract, Results and Conclusion"),
            (WilsonConcurrent2012, "Abstract")),

        C(ClaimKeys.TrainingOlderAdults, ClaimTopic.Training,
            "In randomized trials of healthy adults aged 65 and over, resistance training substantially improved muscle strength and had smaller effects on muscle size (the authors note low study quality and treat the size findings as preliminary). The NSCA position statement describes resistance training as a powerful intervention against the age-related loss of muscle strength and mass, and gives program design recommendations for older adults, including for frailty, sarcopenia and other chronic conditions.",
            new() { ["minAge"] = 65 },
            "65 is the meta-analysis's inclusion criterion (mean age 65 or older); the app shows this note from that age.",
            (BordeOlderAdults2015, "Abstract, Results and Conclusions"),
            (NscaOlderAdults2019, "Abstract")),

        C(ClaimKeys.TrainingMenstrualCycle, ClaimTopic.Training,
            "A meta-analysis of 78 studies in women with regular cycles found that exercise performance might be trivially lower in the early follicular phase than in other phases. Because the effect was trivial, varied widely between studies and most studies were of low quality, the authors concluded that no general guidelines can be formed, and recommended a personal approach based on how each woman responds. A systematic review of 17 resistance training studies found conflicting results from small studies.",
            new(),
            null,
            (McNultyMenstrual2020, "Abstract, Results and Conclusion"),
            (ThompsonMenstrualRt2020, "Abstract, Results and Conclusions")),

        C(ClaimKeys.TrainingFreeWeightsMachines, ClaimTopic.Training,
            "Two meta-analyses found no difference in muscle growth between training with free weights and with machines. Strength gains were specific to the equipment trained with: each group improved more when tested on its own kind of equipment, and similarly on a neutral test. The authors conclude the choice can follow preference, goals and what a person is more likely to keep doing.",
            new(),
            null,
            (HaugenFreeWeights2023, "Abstract, Results and Conclusion"),
            (HeidelFreeWeights2022, "Abstract, Evidence synthesis and Conclusions")),

        C(ClaimKeys.HealthAerobicActivity, ClaimTopic.Training,
            "The WHO 2020 guidelines recommend that all adults do 150-300 minutes of moderate-intensity or 75-150 minutes of vigorous-intensity aerobic activity per week (or an equivalent combination), and regular muscle-strengthening activity. Some activity is better than none, and more is better for health.",
            new() { ["moderateMinMin"] = 150, ["moderateMaxMin"] = 300, ["vigorousMinMin"] = 75, ["vigorousMaxMin"] = 150 },
            null,
            (Who2020, "Abstract, Results (adults)")),

        C(ClaimKeys.SupplementCreatine, ClaimTopic.Supplements,
            "Creatine monohydrate at 3-5 g/day is among the supplements an off-season bodybuilding review lists as possibly beneficial. The ISSN position stand reports that short- and long-term creatine supplementation is safe and well tolerated in healthy people.",
            new() { ["minGPerDay"] = 3, ["maxGPerDay"] = 5 },
            null,
            (IrakiOffseason2019, "Abstract"),
            (IssnCreatine2017, "Abstract")),
    ];

    private static Claim C(string id, ClaimTopic topic, string statement, Dictionary<string, double> parameters,
        string? parameterNotes, params (string SourceId, string Locator)[] citations) => new()
    {
        Id = id,
        Topic = topic,
        Statement = statement,
        Parameters = parameters,
        ParameterNotes = parameterNotes,
        Citations = citations.Select(c => new ClaimCitation { SourceId = c.SourceId, Locator = c.Locator }).ToList(),
        Status = ClaimStatus.Approved,
        ReviewedBy = Reviewer,
        ReviewedAtUtc = VerifiedOn,
        ReviewSearchTerm = SearchTerms.GetValueOrDefault(id),
    };
}
