using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Core.Training;

/// <summary>
/// The kinds of change a user can ask for. Requests are structured (not free text) on purpose: each type maps
/// to a deterministic, testable profile change, so the app never has to guess what the user meant.
/// Free-text requests are stored as <see cref="Note"/> for the developer to review and are never acted on automatically.
/// </summary>
public enum AdjustmentType { ChangeDaysPerWeek, ExcludeExercise, IncludeExercise, SetEquipment, EmphasizeMuscle, RemoveEmphasis, Note }

public enum AdjustmentStatus { Applied, Rejected, Recorded }

/// <summary>A user's request to change their plan, and what happened (MongoDB collection <c>adjustments</c>).</summary>
public sealed class AdjustmentRequest
{
    public string Id { get; set; } = Ids.New();
    public string UserId { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public AdjustmentType Type { get; set; }

    public int? DaysPerWeek { get; set; }
    public string? ExerciseId { get; set; }
    public List<Equipment>? Equipment { get; set; }
    public Muscle? Muscle { get; set; }

    /// <summary>The user's own words (for example "left shoulder pain on overhead pressing").</summary>
    public string? UserNote { get; set; }

    public AdjustmentStatus Status { get; set; }
    public string Outcome { get; set; } = "";
    public string? ResultingPlanId { get; set; }
    public int? ResultingPlanVersion { get; set; }
}

/// <summary>
/// Applies an adjustment to a COPY of the profile. The caller then regenerates the plan from the copy and only
/// saves both if generation succeeds, so a request that would leave the user without a valid plan changes nothing.
/// </summary>
public static class AdjustmentEngine
{
    public sealed record Result(UserProfile? UpdatedProfile, string Description, string? Error);

    public static Result Apply(UserProfile profile, AdjustmentRequest request, IReadOnlyList<Exercise> catalog, EvidenceContext evidence)
    {
        var p = Clone(profile);
        string Name(string id) => catalog.FirstOrDefault(x => x.Id == id)?.Name ?? id;

        switch (request.Type)
        {
            case AdjustmentType.ChangeDaysPerWeek:
                if (request.DaysPerWeek is not (>= 2 and <= 6))
                    return new(null, "", "Days per week must be between 2 and 6.");
                p.DaysPerWeek = request.DaysPerWeek.Value;
                return new(p, $"Training days changed from {profile.DaysPerWeek} to {p.DaysPerWeek} per week.", null);

            case AdjustmentType.ExcludeExercise:
                if (request.ExerciseId is null || catalog.All(x => x.Id != request.ExerciseId))
                    return new(null, "", "Unknown exercise.");
                if (!p.ExcludedExerciseIds.Contains(request.ExerciseId)) p.ExcludedExerciseIds.Add(request.ExerciseId);
                return new(p, $"Removed {Name(request.ExerciseId)}; the plan now uses an alternative for the same muscle where one is available.", null);

            case AdjustmentType.IncludeExercise:
                if (request.ExerciseId is null || !p.ExcludedExerciseIds.Remove(request.ExerciseId))
                    return new(null, "", "That exercise is not currently excluded.");
                return new(p, $"{Name(request.ExerciseId)} is allowed again.", null);

            case AdjustmentType.SetEquipment:
                if (request.Equipment is not { Count: > 0 })
                    return new(null, "", "Choose at least one type of equipment.");
                p.AvailableEquipment = request.Equipment.Distinct().ToList();
                return new(p, $"Available equipment set to: {string.Join(", ", p.AvailableEquipment)}.", null);

            case AdjustmentType.EmphasizeMuscle:
            {
                if (request.Muscle is null) return new(null, "", "Choose a muscle.");
                // Adding volume is itself advice, so it needs its own trusted evidence.
                var volume = evidence.Check(ClaimKeys.TrainingVolume);
                if (!volume.TryParam("emphasisExtraSets", out var extra))
                    return new(null, "", $"Cannot add volume: {volume.Reason ?? "the volume claim has no emphasis parameter."}");
                if (!p.EmphasizedMuscles.Contains(request.Muscle.Value)) p.EmphasizedMuscles.Add(request.Muscle.Value);
                return new(p, $"{request.Muscle} gets {extra:0} extra weekly sets.", null);
            }

            case AdjustmentType.RemoveEmphasis:
                if (request.Muscle is null || !p.EmphasizedMuscles.Remove(request.Muscle.Value))
                    return new(null, "", "That muscle is not currently emphasized.");
                return new(p, $"{request.Muscle} is back to standard volume.", null);

            case AdjustmentType.Note:
                return new(null, "Saved with your plan history. Notes are not read by a person and do not change your plan, because the app only changes plans with rules backed by trusted evidence. For pain or injury, talk to a health professional. To avoid a specific exercise now, use \"Remove an exercise\".", null);

            default:
                return new(null, "", "Unsupported adjustment type.");
        }
    }

    /// <summary>
    /// Deep copy, so a rejected adjustment never touches the stored profile. Every property must be copied:
    /// a test (Clone_copies_every_property) fails if a new one is added to UserProfile but not here.
    /// </summary>
    public static UserProfile Clone(UserProfile p) => new()
    {
        Id = p.Id,
        OwnerId = p.OwnerId,
        DisplayName = p.DisplayName,
        Sex = p.Sex,
        BirthYear = p.BirthYear,
        HeightCm = p.HeightCm,
        BodyweightKg = p.BodyweightKg,
        Experience = p.Experience,
        Goal = p.Goal,
        DaysPerWeek = p.DaysPerWeek,
        Units = p.Units,
        AvailableEquipment = [.. p.AvailableEquipment],
        ExcludedExerciseIds = [.. p.ExcludedExerciseIds],
        EmphasizedMuscles = [.. p.EmphasizedMuscles],
        MaintenanceCaloriesKcal = p.MaintenanceCaloriesKcal,
        LoadIncrementsKg = new(p.LoadIncrementsKg),
        CreatedAtUtc = p.CreatedAtUtc,
    };
}
