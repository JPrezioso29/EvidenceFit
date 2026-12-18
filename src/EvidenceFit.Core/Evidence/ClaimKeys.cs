namespace EvidenceFit.Core.Evidence;

/// <summary>
/// The claim keys the engines depend on, and the parameters each one must provide.
/// If a developer edits or retires one of these claims, the engine that uses it returns "no answer"
/// for that piece of advice instead of falling back to a built-in number. There are no built-in numbers.
/// </summary>
public static class ClaimKeys
{
    // Training structure (PlanGenerator)
    public const string TrainingFrequency = "training.frequency";            // minSessionsPerMuscle
    public const string TrainingWeeklyDays = "training.weekly-days";         // noviceMin/Max, intermediateMin/Max, advancedMin/Max
    public const string TrainingVolume = "training.volume";                  // weeklySetsPerMuscle, emphasisExtraSets
    public const string TrainingRepRange = "training.rep-range";             // noviceMin/Max, compoundMin/Max, isolationMin/Max
    public const string TrainingProximityToFailure = "training.proximity-to-failure"; // targetRirMin, targetRirMax
    public const string TrainingRest = "training.rest";                      // restSeconds
    public const string TrainingRestTrainedCompound = "training.rest.trained-compound"; // restSeconds
    public const string TrainingExerciseOrder = "training.exercise-order";
    public const string TrainingWarmUp = "training.warm-up";
    public const string TrainingConcurrentCardio = "training.concurrent-cardio";
    public const string TrainingOlderAdults = "training.older-adults";   // (no parameters)
    public const string TrainingMenstrualCycle = "training.menstrual-cycle"; // (no parameters)
    public const string TrainingFreeWeightsMachines = "training.free-weights-vs-machines"; // (no parameters)
    public const string HealthAerobicActivity = "health.aerobic-activity"; // moderateMinMin/Max, vigorousMinMin/Max (minutes per week)

    // Progression (ProgressionEngine)
    public const string ProgressionLoadIncrease = "progression.load-increase"; // repsOverTarget, minIncreasePct, maxIncreasePct
    public const string ProgressionAutoregulation = "progression.autoregulation"; // minDecreasePct, maxDecreasePct
    public const string ProgressionInitialLoad = "progression.initial-load";  // (no parameters)
    public const string ProgressionStallVariation = "progression.stall-variation"; // stallSessions

    // Nutrition (NutritionAdvisor)
    public const string NutritionRestingEnergy = "nutrition.resting-energy";  // (equation, no parameters)
    public const string NutritionEnergyBuild = "nutrition.energy.build";     // surplusPctMin, surplusPctMax, gainPctPerWeekMin, gainPctPerWeekMax
    public const string NutritionEnergyCut = "nutrition.energy.cut";         // lossPctPerWeekMin, lossPctPerWeekMax
    public const string NutritionProteinBuild = "nutrition.protein.build";   // minGPerKg, maxGPerKg
    public const string NutritionProteinCut = "nutrition.protein.cut";       // minGPerKg, maxGPerKg
    public const string NutritionProteinPerMealBuild = "nutrition.protein.per-meal.build"; // minGPerKg, maxGPerKg, mealsMin, mealsMax
    public const string NutritionProteinPerMealCut = "nutrition.protein.per-meal.cut"; // minGPerKg, maxGPerKg, mealsMin, mealsMax
    public const string NutritionFatBuild = "nutrition.fat.build";           // minGPerKg, maxGPerKg
    public const string NutritionFatCut = "nutrition.fat.cut";               // minPctKcal, maxPctKcal
    public const string NutritionCarbBuild = "nutrition.carb.build";         // minGPerKgLow, minGPerKgHigh

    // Recovery and supplements
    public const string RecoverySleep = "recovery.sleep";                    // minHours
    public const string RecoveryDeload = "recovery.deload";                  // (no parameters)
    public const string SupplementCreatine = "supplement.creatine";          // minGPerDay, maxGPerDay
}

