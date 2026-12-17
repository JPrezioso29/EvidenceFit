using EvidenceFit.Core.Training;
using static EvidenceFit.Core.Training.Equipment;
using static EvidenceFit.Core.Training.Muscle;

namespace EvidenceFit.Infrastructure.Seed;

/// <summary>
/// The exercise catalog. This is descriptive data (what an exercise trains and what it needs), not advice,
/// so it carries no citations. "Compound" means multi-joint.
/// </summary>
public static class SeedExercises
{
    public static IReadOnlyList<Exercise> All { get; } =
    [
        // Chest
        X("barbell-bench-press", "Barbell bench press", Chest, true, [Barbell, Bench], Triceps, Shoulders),
        X("dumbbell-bench-press", "Dumbbell bench press", Chest, true, [Dumbbell, Bench], Triceps, Shoulders),
        X("incline-dumbbell-press", "Incline dumbbell press", Chest, true, [Dumbbell, Bench], Shoulders, Triceps),
        X("machine-chest-press", "Machine chest press", Chest, true, [Machine], Triceps, Shoulders),
        X("push-up", "Push-up", Chest, true, [Bodyweight], bodyweight: true, secondary: [Triceps, Shoulders]),
        X("cable-fly", "Cable fly", Chest, false, [Cable]),
        X("dumbbell-fly", "Dumbbell fly", Chest, false, [Dumbbell, Bench]),

        // Back
        X("barbell-row", "Barbell row", Back, true, [Barbell], Biceps),
        X("one-arm-dumbbell-row", "One-arm dumbbell row", Back, true, [Dumbbell, Bench], Biceps),
        X("lat-pulldown", "Lat pulldown", Back, true, [Cable], Biceps),
        X("seated-cable-row", "Seated cable row", Back, true, [Cable], Biceps),
        X("pull-up", "Pull-up", Back, true, [PullUpBar], bodyweight: true, secondary: [Biceps]),
        X("straight-arm-pulldown", "Straight-arm pulldown", Back, false, [Cable]),

        // Shoulders
        X("overhead-barbell-press", "Overhead barbell press", Shoulders, true, [Barbell], Triceps),
        X("dumbbell-shoulder-press", "Dumbbell shoulder press", Shoulders, true, [Dumbbell], Triceps),
        X("machine-shoulder-press", "Machine shoulder press", Shoulders, true, [Machine], Triceps),
        X("dumbbell-lateral-raise", "Dumbbell lateral raise", Shoulders, false, [Dumbbell]),
        X("cable-lateral-raise", "Cable lateral raise", Shoulders, false, [Cable]),

        // Biceps
        X("barbell-curl", "Barbell curl", Biceps, false, [Barbell]),
        X("dumbbell-curl", "Dumbbell curl", Biceps, false, [Dumbbell]),
        X("cable-curl", "Cable curl", Biceps, false, [Cable]),

        // Triceps
        X("close-grip-bench-press", "Close-grip bench press", Triceps, true, [Barbell, Bench], Chest),
        X("dip", "Dip", Triceps, true, [Bodyweight], bodyweight: true, secondary: [Chest, Shoulders]),
        X("cable-pushdown", "Cable triceps pushdown", Triceps, false, [Cable]),
        X("overhead-dumbbell-extension", "Overhead dumbbell triceps extension", Triceps, false, [Dumbbell]),

        // Quads
        X("back-squat", "Barbell back squat", Quads, true, [Barbell], Glutes),
        X("goblet-squat", "Goblet squat", Quads, true, [Dumbbell], Glutes),
        X("leg-press", "Leg press", Quads, true, [Machine], Glutes),
        X("bulgarian-split-squat", "Bulgarian split squat", Quads, true, [Dumbbell, Bench], Glutes),
        X("leg-extension", "Leg extension", Quads, false, [Machine]),

        // Hamstrings
        X("romanian-deadlift", "Romanian deadlift", Hamstrings, true, [Barbell], Glutes, Back),
        X("dumbbell-romanian-deadlift", "Dumbbell Romanian deadlift", Hamstrings, true, [Dumbbell], Glutes),
        X("lying-leg-curl", "Lying leg curl", Hamstrings, false, [Machine]),
        X("seated-leg-curl", "Seated leg curl", Hamstrings, false, [Machine]),

        // Glutes
        X("barbell-hip-thrust", "Barbell hip thrust", Glutes, true, [Barbell, Bench], Hamstrings),
        X("dumbbell-hip-thrust", "Dumbbell hip thrust", Glutes, true, [Dumbbell, Bench], Hamstrings),
        X("glute-bridge", "Glute bridge", Glutes, true, [Bodyweight], bodyweight: true, secondary: [Hamstrings]),
        X("cable-kickback", "Cable glute kickback", Glutes, false, [Cable]),

        // Calves
        X("standing-calf-raise", "Standing calf raise (machine)", Calves, false, [Machine]),
        X("dumbbell-calf-raise", "Dumbbell calf raise", Calves, false, [Dumbbell]),
        X("bodyweight-calf-raise", "Bodyweight calf raise", Calves, false, [Bodyweight], bodyweight: true),

        // Abs
        X("cable-crunch", "Cable crunch", Abs, false, [Cable]),
        X("hanging-leg-raise", "Hanging leg raise", Abs, false, [PullUpBar], bodyweight: true),
        X("crunch", "Crunch", Abs, false, [Bodyweight], bodyweight: true),
    ];

    private static Exercise X(string id, string name, Muscle primary, bool compound, Equipment[] equipment, params Muscle[] secondary) =>
        new() { Id = id, Name = name, PrimaryMuscle = primary, IsCompound = compound, Equipment = [.. equipment], SecondaryMuscles = [.. secondary] };

    private static Exercise X(string id, string name, Muscle primary, bool compound, Equipment[] equipment, bool bodyweight, Muscle[]? secondary = null) =>
        new() { Id = id, Name = name, PrimaryMuscle = primary, IsCompound = compound, Equipment = [.. equipment], IsBodyweight = bodyweight, SecondaryMuscles = [.. secondary ?? []] };
}
