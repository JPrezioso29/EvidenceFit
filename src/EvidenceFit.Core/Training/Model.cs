using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Core.Training;

public enum Muscle { Chest, Back, Shoulders, Biceps, Triceps, Quads, Hamstrings, Glutes, Calves, Abs }

public enum Equipment { Barbell, Dumbbell, Cable, Machine, Bench, PullUpBar, Bodyweight }

public enum Sex { Male, Female }

/// <summary>Training status, using the definitions in the ACSM 2009 position stand (novice: no or lapsed training; intermediate: ~6 months; advanced: years).</summary>
public enum Experience { Novice, Intermediate, Advanced }

public enum PhysiqueGoal { BuildMuscle, LoseFat }

public enum UnitSystem { Kg, Lb }

/// <summary>
/// A user's profile. Everything the plan generator needs is here, so a plan is a pure function of
/// (profile, exercise catalog, evidence). User adjustment requests work by editing this profile and regenerating.
/// Stored in the MongoDB collection <c>profiles</c>. All weights are stored in kilograms; the UI converts for display.
/// </summary>
public sealed class UserProfile
{
    /// <summary>
    /// The profile id. For historical reasons every other collection calls this <c>UserId</c>, and API routes
    /// call it <c>{userId}</c>: in both places it means this profile, not the signed-in account.
    /// </summary>
    public string Id { get; set; } = Ids.New();

    /// <summary>
    /// Who owns this profile. There are no accounts (ADR-022): every profile in a data file belongs to
    /// <c>LocalOwner.Id</c> ("local"). The API still checks ownership in one place (ProfileOwnershipFilter), so a
    /// profile with any other owner, for example an empty one, is unreachable, which is the safe default.
    /// </summary>
    public string OwnerId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public Sex Sex { get; set; }
    public int BirthYear { get; set; }
    public double HeightCm { get; set; }
    public double BodyweightKg { get; set; }
    public Experience Experience { get; set; }
    public PhysiqueGoal Goal { get; set; } = PhysiqueGoal.BuildMuscle;
    public int DaysPerWeek { get; set; } = 3;
    public UnitSystem Units { get; set; } = UnitSystem.Kg;
    public List<Equipment> AvailableEquipment { get; set; } = Enum.GetValues<Equipment>().ToList();
    public List<string> ExcludedExerciseIds { get; set; } = new();
    public List<Muscle> EmphasizedMuscles { get; set; } = new();

    /// <summary>
    /// Daily calories at which the user's weight stays stable, as observed by the user. Optional.
    /// The app has no trusted source for estimating total daily energy expenditure from activity,
    /// so calorie targets are only given when the user supplies this.
    /// </summary>
    public double? MaintenanceCaloriesKcal { get; set; }

    /// <summary>Smallest load jump available per equipment type, in kg (keyed by <see cref="Equipment"/> name).</summary>
    public Dictionary<string, double> LoadIncrementsKg { get; set; } = DefaultIncrements(UnitSystem.Kg);

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public int AgeYears(DateTime nowUtc) => nowUtc.Year - BirthYear;

    public double IncrementFor(Exercise exercise)
    {
        // An exercise's load moves in steps of its main loaded equipment.
        foreach (var eq in new[] { Equipment.Barbell, Equipment.Dumbbell, Equipment.Machine, Equipment.Cable })
            if (exercise.Equipment.Contains(eq) && LoadIncrementsKg.TryGetValue(eq.ToString(), out var inc) && inc > 0)
                return inc;
        return LoadIncrementsKg.TryGetValue(Equipment.Bodyweight.ToString(), out var bw) && bw > 0 ? bw : 2.5;
    }

    public const double KgPerLb = 0.45359237;

    /// <summary>Typical smallest jumps for gym equipment. These are equipment facts, not advice; users can change them.</summary>
    public static Dictionary<string, double> DefaultIncrements(UnitSystem units) => units == UnitSystem.Kg
        ? new() { ["Barbell"] = 2.5, ["Dumbbell"] = 2.0, ["Cable"] = 2.5, ["Machine"] = 5.0, ["Bodyweight"] = 2.5 }
        : new() { ["Barbell"] = 5 * KgPerLb, ["Dumbbell"] = 5 * KgPerLb, ["Cable"] = 5 * KgPerLb, ["Machine"] = 10 * KgPerLb, ["Bodyweight"] = 5 * KgPerLb };
}

/// <summary>An exercise in the catalog (MongoDB collection <c>exercises</c>). Catalog data is descriptive, not advice.</summary>
public sealed class Exercise
{
    /// <summary>Stable slug such as <c>barbell-bench-press</c>.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Muscle PrimaryMuscle { get; set; }
    public List<Muscle> SecondaryMuscles { get; set; } = new();

    /// <summary>All of these are required to perform the exercise.</summary>
    public List<Equipment> Equipment { get; set; } = new();

    /// <summary>Multi-joint exercise. Used for exercise order (multi-joint first) and rep ranges.</summary>
    public bool IsCompound { get; set; }

    /// <summary>True when the load is the lifter's body (push-ups, pull-ups). Percentage load rules do not apply.</summary>
    public bool IsBodyweight { get; set; }
}

/// <summary>
/// One version of a user's plan (MongoDB collection <c>plans</c>). Plans are never edited in place:
/// regenerating or adjusting creates a new version and deactivates the old one, so history is preserved.
/// </summary>
public sealed class TrainingPlan
{
    public string Id { get; set; } = Ids.New();
    public string UserId { get; set; } = "";
    public int Version { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string SplitName { get; set; } = "";
    public List<PlanDay> Days { get; set; } = new();

    /// <summary>Claims the plan's overall structure relies on (split and weekly volume). Re-checked every time the plan is shown.</summary>
    public List<string> StructureClaimIds { get; set; } = new();

    /// <summary>Things the generator could not do (for example "no exercise for Calves with your equipment").</summary>
    public List<string> Warnings { get; set; } = new();

    /// <summary>Why this version exists ("Generated from profile", or the adjustment that produced it).</summary>
    public string Origin { get; set; } = "";
}

public sealed class PlanDay
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public List<PlannedExercise> Exercises { get; set; } = new();
}

/// <summary>A prescription for one exercise on one day. Rest and RIR are nullable: they are left empty when their evidence is not trusted.</summary>
public sealed class PlannedExercise
{
    public string ExerciseId { get; set; } = "";
    public string ExerciseName { get; set; } = "";
    public Muscle PrimaryMuscle { get; set; }
    public bool IsCompound { get; set; }
    public int Sets { get; set; }
    public int RepMin { get; set; }
    public int RepMax { get; set; }
    public int? TargetRirMin { get; set; }
    public int? TargetRirMax { get; set; }
    public int? RestSeconds { get; set; }

    /// <summary>Claims behind this prescription. If any becomes unsupported, the UI hides the prescription and says why.</summary>
    public List<string> ClaimIds { get; set; } = new();
}

/// <summary>A completed workout session (MongoDB collection <c>workouts</c>).</summary>
public sealed class WorkoutLog
{
    public string Id { get; set; } = Ids.New();
    public string UserId { get; set; } = "";
    public string PlanId { get; set; } = "";
    public int PlanVersion { get; set; }
    public int DayIndex { get; set; }
    public DateTime PerformedAtUtc { get; set; } = DateTime.UtcNow;
    public List<ExerciseLog> Exercises { get; set; } = new();
    public string? Notes { get; set; }
}

public sealed class ExerciseLog
{
    public string ExerciseId { get; set; } = "";
    public List<SetLog> Sets { get; set; } = new();
}

/// <summary>
/// One performed set. Difficulty is recorded as Repetitions In Reserve (RIR): how many more reps the
/// user could have done. RIR 0 means failure. RPE = 10 - RIR (Zourdos et al., 2016).
/// </summary>
public sealed class SetLog
{
    public double WeightKg { get; set; }
    public int Reps { get; set; }
    public int? Rir { get; set; }
}
