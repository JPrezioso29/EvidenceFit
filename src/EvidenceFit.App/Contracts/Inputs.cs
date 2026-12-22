using System.ComponentModel.DataAnnotations;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;

namespace EvidenceFit.App.Contracts;

// Request bodies. They are separate from the domain classes so clients can never set server-owned fields
// (ids, timestamps, verification status, review status): the "mass assignment" problem.
// The attributes below are checked before any service runs: by [ApiController] in the workbench and desktop app
// (400 with details), and by Bridge/InputValidator.cs in the Android app (the same 400).

public sealed class ProfileInput
{
    [Required, StringLength(60, MinimumLength = 1)] public string DisplayName { get; set; } = "";
    public Sex Sex { get; set; }
    [Range(1900, 2015)] public int BirthYear { get; set; }
    [Range(100, 250)] public double HeightCm { get; set; }
    [Range(30, 300)] public double BodyweightKg { get; set; }
    public Experience Experience { get; set; }
    public PhysiqueGoal Goal { get; set; }
    [Range(2, 6)] public int DaysPerWeek { get; set; } = 3;
    public UnitSystem Units { get; set; }
    [MinLength(1)] public List<Equipment> AvailableEquipment { get; set; } = [];
    [Range(800, 10000)] public double? MaintenanceCaloriesKcal { get; set; }
    /// <summary>Optional; defaults are chosen from <see cref="Units"/> when a profile is created.</summary>
    public Dictionary<string, double>? LoadIncrementsKg { get; set; }
}

public sealed class AdjustmentInput
{
    public AdjustmentType Type { get; set; }
    public int? DaysPerWeek { get; set; }
    public string? ExerciseId { get; set; }
    public List<Equipment>? Equipment { get; set; }
    public Muscle? Muscle { get; set; }
    [StringLength(1000)] public string? UserNote { get; set; }
}

public sealed class SetInput
{
    [Range(0, 1000)] public double WeightKg { get; set; }
    [Range(0, 100)] public int Reps { get; set; }
    /// <summary>Reps in reserve. Null if the user did not record difficulty (treated as 0, the conservative reading).</summary>
    [Range(0, 10)] public int? Rir { get; set; }
}

public sealed class ExerciseLogInput
{
    [Required] public string ExerciseId { get; set; } = "";
    public List<SetInput> Sets { get; set; } = [];
}

public sealed class WorkoutInput
{
    [Range(0, 6)] public int DayIndex { get; set; }
    public DateTime? PerformedAtUtc { get; set; }
    [MinLength(1)] public List<ExerciseLogInput> Exercises { get; set; } = [];
    [StringLength(2000)] public string? Notes { get; set; }
}

public sealed class BodyweightInput
{
    public DateTime DateUtc { get; set; }
    [Range(30, 300)] public double WeightKg { get; set; }
}

public sealed class RuleInput
{
    public RuleTarget Target { get; set; }
    [Required, StringLength(300, MinimumLength = 1)] public string Value { get; set; } = "";
    public RuleAction Action { get; set; }
    [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = "";
}

public sealed class PubMedImportInput
{
    [MinLength(1), MaxLength(100)] public List<string> Pmids { get; set; } = [];
}

public sealed class PubMedSearchInput
{
    [Required, StringLength(300, MinimumLength = 2)] public string Term { get; set; } = "";
    [Range(1, 50)] public int MaxResults { get; set; } = 10;
    /// <summary>Restrict to meta-analyses, systematic reviews and guidelines.</summary>
    public bool ReviewsOnly { get; set; } = true;
}

public sealed class WebSourceInput
{
    [Required, Url] public string Url { get; set; } = "";
    [Required, StringLength(500)] public string Title { get; set; } = "";
    [StringLength(300)] public string Authors { get; set; } = "";
    /// <summary>Publisher or organization (stored as Journal so journal rules work for it too).</summary>
    [Required, StringLength(200)] public string Publisher { get; set; } = "";
    [Range(1900, 2100)] public int? Year { get; set; }
    public EvidenceType EvidenceType { get; set; } = EvidenceType.Other;
    /// <summary>The developer confirms they opened the page and checked it says what the claim will cite it for.</summary>
    public bool DeveloperVerified { get; set; }
}

public sealed class ClaimInput
{
    public ClaimTopic Topic { get; set; }
    [Required, StringLength(2000, MinimumLength = 10)] public string Statement { get; set; } = "";
    public Dictionary<string, double> Parameters { get; set; } = new();
    [StringLength(2000)] public string? ParameterNotes { get; set; }
    [MinLength(1)] public List<CitationInput> Citations { get; set; } = [];
    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;
    /// <summary>Optional PubMed query used to look for newer reviews of this topic (ADR-016).</summary>
    [StringLength(500)] public string? ReviewSearchTerm { get; set; }
    /// <summary>Optional note kept with this revision, for example why the claim changed.</summary>
    [StringLength(1000)] public string? Note { get; set; }
}

public sealed class ReReviewInput
{
    /// <summary>What was checked, for example "Re-read both sources and the 2026 meta-analysis; conclusions unchanged."</summary>
    [Required, StringLength(1000, MinimumLength = 10)] public string Note { get; set; } = "";
}

public sealed class CitationInput
{
    [Required] public string SourceId { get; set; } = "";
    [Required, StringLength(300, MinimumLength = 2)] public string Locator { get; set; } = "";
}
