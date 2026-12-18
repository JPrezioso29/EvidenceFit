using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Nutrition;
using EvidenceFit.Core.Training;

namespace EvidenceFit.Infrastructure.Stores;

// The data-access contracts (docs/DECISIONS.md, ADR-020 and ADR-022). Two kinds of data, stored apart:
//   - Evidence (sources, claims, developer rules, exercises): MongoDB on the developer's PC (MongoEvidenceStore,
//     MongoExerciseStore), edited there and shipped inside each app release (LocalEvidenceStore reads that copy).
//   - Personal data (profiles, plans, workouts, bodyweight, notes, a person's own rules): always a file on the
//     device (Stores/Local). The developer's own test profiles too: personal data is never in MongoDB.
// Services, controllers and the Core engines only see these interfaces, so they behave the same everywhere.

public interface IEvidenceStore
{
    /// <summary>Everything needed to answer "is this claim supported for this user?".</summary>
    Task<EvidenceContext> LoadContextAsync(string? userId, CancellationToken ct = default);

    Task<List<Source>> ListSourcesAsync(CancellationToken ct = default);
    Task<Source?> GetSourceAsync(string id, CancellationToken ct = default);
    Task<Source?> GetSourceByPmidAsync(string pmid, CancellationToken ct = default);
    Task InsertSourceAsync(Source s, CancellationToken ct = default);
    Task ReplaceSourceAsync(Source s, CancellationToken ct = default);

    Task<List<Claim>> ListClaimsAsync(CancellationToken ct = default);
    Task<Claim?> GetClaimAsync(string id, CancellationToken ct = default);
    /// <summary>Saves a claim and appends its revision; the only way claims are written.</summary>
    Task<Claim> SaveClaimAsync(Claim c, string changedBy, string change, string? note = null, CancellationToken ct = default);
    Task<List<ClaimRevision>> RevisionsAsync(string claimId, CancellationToken ct = default);
    Task SetNewerEvidenceAsync(string claimId, List<NewerEvidence> found, CancellationToken ct = default);

    Task<List<SourceRule>> GlobalRulesAsync(CancellationToken ct = default);
    Task<List<SourceRule>> UserRulesAsync(string userId, CancellationToken ct = default);
    Task InsertRuleAsync(SourceRule r, CancellationToken ct = default);
    Task<bool> DeleteRuleAsync(string ruleId, RuleScope scope, string? userId, CancellationToken ct = default);
}

public interface IProfileStore
{
    /// <summary>The profiles one account owns. There is deliberately no "list every profile" method.</summary>
    Task<List<UserProfile>> ListForOwnerAsync(string ownerId, CancellationToken ct = default);
    Task<UserProfile?> GetAsync(string id, CancellationToken ct = default);
    Task InsertAsync(UserProfile p, CancellationToken ct = default);
    /// <summary>Must refuse a profile without an owner: saving one would lock its owner out of it.</summary>
    Task ReplaceAsync(UserProfile p, CancellationToken ct = default);
}

public interface IExerciseStore
{
    Task<List<Exercise>> AllAsync(CancellationToken ct = default);
}

public interface IPlanStore
{
    Task<TrainingPlan?> GetActiveAsync(string userId, CancellationToken ct = default);
    Task<List<TrainingPlan>> HistoryAsync(string userId, CancellationToken ct = default);
    /// <summary>Saves a plan as the user's new active version (version number + 1) and deactivates older ones.</summary>
    Task SaveNewVersionAsync(TrainingPlan plan, CancellationToken ct = default);
}

public interface IWorkoutStore
{
    Task InsertAsync(WorkoutLog w, CancellationToken ct = default);
    Task<List<WorkoutLog>> RecentAsync(string userId, int limit, CancellationToken ct = default);
    Task<WorkoutLog?> LastForPlanAsync(string userId, string planId, CancellationToken ct = default);
    /// <summary>The latest sessions of one exercise, newest first, from any plan version.</summary>
    Task<List<ExerciseSession>> RecentSessionsForExerciseAsync(string userId, string exerciseId, int limit, CancellationToken ct = default);
    /// <summary>Every workout of a profile since a date, oldest first.</summary>
    Task<List<WorkoutLog>> SinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default);
    /// <summary>The sets entered but not yet saved as a workout, if any.</summary>
    Task<WorkoutDraft?> GetDraftAsync(string userId, CancellationToken ct = default);
    /// <summary>Replaces the profile's draft.</summary>
    Task SaveDraftAsync(WorkoutDraft draft, CancellationToken ct = default);
    Task DeleteDraftAsync(string userId, CancellationToken ct = default);
}

/// <summary>Settings that belong to the person, not to one profile. Stored in the data file (ADR-025).</summary>
public sealed class AppSettings
{
    /// <summary>The profile shown when the app opens.</summary>
    public string? ActiveProfileId { get; set; }
    /// <summary>"system", "light" or "dark".</summary>
    public string Theme { get; set; } = "system";
    /// <summary>Bar weight for the plate calculator per unit system ("Kg", "Lb"); missing means the usual bar.</summary>
    public Dictionary<string, double> BarWeight { get; set; } = [];
}

/// <summary>
/// The workout screen's unsaved entries, saved as the person types so closing the app mid-workout loses nothing
/// (ADR-025). Values are kept exactly as typed, in the profile's display units; they become a workout only when
/// the person presses Save.
/// </summary>
public sealed class WorkoutDraft
{
    public string UserId { get; set; } = "";
    public string PlanId { get; set; } = "";
    public int DayIndex { get; set; }
    /// <summary>Exercise id to its set rows.</summary>
    public Dictionary<string, List<DraftSet>> Sets { get; set; } = [];
    public DateTime SavedAtUtc { get; set; }
}

public sealed class DraftSet
{
    public string Weight { get; set; } = "";
    public string Reps { get; set; } = "";
    public string Rir { get; set; } = "";
}

public interface IBodyweightStore
{
    /// <summary>One entry per profile per day; logging again on the same day replaces it.</summary>
    Task UpsertAsync(BodyweightEntry e, CancellationToken ct = default);
    Task<List<BodyweightEntry>> RecentAsync(string userId, int days, CancellationToken ct = default);
}

public interface IAdjustmentStore
{
    Task InsertAsync(AdjustmentRequest a, CancellationToken ct = default);
    /// <summary>The profile's latest 50 requests, newest first.</summary>
    Task<List<AdjustmentRequest>> ForUserAsync(string userId, CancellationToken ct = default);
    /// <summary>Free-text notes from all profiles (developer page on the server; the installed app has one user).</summary>
    Task<List<AdjustmentRequest>> NotesAsync(CancellationToken ct = default);
}

/// <summary>Everything stored about one training profile, as exported.</summary>
public sealed record ProfileData(
    UserProfile Profile,
    List<TrainingPlan> Plans,
    List<WorkoutLog> Workouts,
    List<BodyweightEntry> Bodyweight,
    List<AdjustmentRequest> Adjustments,
    List<SourceRule> SourceRules);

public interface IPersonalDataStore
{
    /// <summary>Everything stored about one profile, or null if it does not exist.</summary>
    Task<ProfileData?> ExportProfileAsync(string profileId, CancellationToken ct = default);
    /// <summary>Permanently deletes one profile and all of its data.</summary>
    Task DeleteProfileAsync(string profileId, CancellationToken ct = default);
}
