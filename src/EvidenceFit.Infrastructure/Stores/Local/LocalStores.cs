using System.Text.Json;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Nutrition;
using EvidenceFit.Core.Training;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Infrastructure.Stores.Local;

/// <summary>
/// What this device has learned about the shipped evidence: PubMed check results per source and newer research
/// per claim (evidence-state.json in the data folder). Kept apart from the bundle so a new app version can ship
/// corrected sources while keeping this device's latest check results.
/// </summary>
public sealed class EvidenceState
{
    public Dictionary<string, SourceCheck> Sources { get; set; } = [];
    public Dictionary<string, List<NewerEvidence>> NewerEvidence { get; set; } = [];
}

public sealed record SourceCheck(VerificationStatus Verification, string? VerificationNote, DateTime? VerifiedAtUtc);

/// <summary>
/// The shipped evidence plus this device's check results. The evidence itself is read-only in the installed
/// app: sources, claims and global rules are edited on the developer's server and arrive with app updates.
/// </summary>
public sealed class LocalEvidence(IOptions<LocalOptions> options, LocalDataFile data, ILogger<LocalEvidence> log)
{
    public const string StateFileName = "evidence-state.json";
    private readonly Lock _gate = new();
    private EvidenceBundle? _bundle;
    private EvidenceState? _state;

    private string StatePath => Path.Combine(data.Directory, StateFileName);

    public EvidenceBundle Bundle
    {
        get
        {
            lock (_gate) return _bundle ??= LoadBundle();
        }
    }

    private EvidenceBundle LoadBundle()
    {
        var path = string.IsNullOrWhiteSpace(options.Value.EvidenceFile)
            ? Path.Combine(AppContext.BaseDirectory, "evidence.json")
            : options.Value.EvidenceFile;
        if (File.Exists(path)) return EvidenceBundle.Read(path);
        log.LogWarning("No evidence file at {Path}; using the evidence compiled into the app.", path);
        return EvidenceBundle.FromSeed();
    }

    /// <summary>Sources with this device's latest check results applied.</summary>
    public List<Source> Sources()
    {
        lock (_gate)
        {
            var state = State();
            return LocalJson.Clone(Bundle.Sources).Select(s =>
            {
                if (state.Sources.TryGetValue(s.Id, out var check))
                    (s.Verification, s.VerificationNote, s.VerifiedAtUtc) = (check.Verification, check.VerificationNote, check.VerifiedAtUtc);
                return s;
            }).ToList();
        }
    }

    public List<Claim> Claims()
    {
        lock (_gate)
        {
            var state = State();
            return LocalJson.Clone(Bundle.Claims).Select(c =>
            {
                if (state.NewerEvidence.TryGetValue(c.Id, out var newer)) c.NewerEvidence = newer;
                return c;
            }).ToList();
        }
    }

    public void RecordCheck(Source s) => Update(st => st.Sources[s.Id] = new SourceCheck(s.Verification, s.VerificationNote, s.VerifiedAtUtc));

    public void RecordNewerEvidence(string claimId, List<NewerEvidence> found) => Update(st => st.NewerEvidence[claimId] = found);

    private void Update(Action<EvidenceState> change)
    {
        lock (_gate)
        {
            var state = State();
            change(state);
            Directory.CreateDirectory(data.Directory);
            var temp = StatePath + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(state, LocalJson.Options));
            File.Move(temp, StatePath, overwrite: true);
        }
    }

    private EvidenceState State()
    {
        if (_state is not null) return _state;
        try
        {
            _state = File.Exists(StatePath)
                ? JsonSerializer.Deserialize<EvidenceState>(File.ReadAllBytes(StatePath), LocalJson.Options) ?? new()
                : new();
        }
        catch (JsonException)
        {
            // Only check results, which the next daily check recreates. Safe to start again.
            log.LogWarning("{File} could not be read; source checks will be redone.", StateFileName);
            _state = new();
        }
        return _state;
    }
}

public sealed class LocalEvidenceStore(LocalEvidence evidence, LocalDataFile data, IOptions<ReviewPolicy> review) : IEvidenceStore
{
    private static NotSupportedException ReadOnly() =>
        new("The installed app's evidence is read-only. Evidence is edited on the developer's server and arrives with app updates.");

    public async Task<EvidenceContext> LoadContextAsync(string? userId, CancellationToken ct = default)
    {
        var user = userId is null ? [] : await UserRulesAsync(userId, ct);
        return new EvidenceContext(evidence.Sources(), evidence.Claims(), evidence.Bundle.GlobalRules, user, review.Value);
    }

    public Task<List<Source>> ListSourcesAsync(CancellationToken ct = default) =>
        Task.FromResult(evidence.Sources().OrderBy(s => s.Title).ToList());
    public Task<Source?> GetSourceAsync(string id, CancellationToken ct = default) =>
        Task.FromResult(evidence.Sources().FirstOrDefault(s => s.Id == id));
    public Task<Source?> GetSourceByPmidAsync(string pmid, CancellationToken ct = default) =>
        Task.FromResult(evidence.Sources().FirstOrDefault(s => s.Pmid == pmid));
    public Task InsertSourceAsync(Source s, CancellationToken ct = default) => throw ReadOnly();

    /// <summary>Only the PubMed check result is kept; everything else about a source comes from the shipped evidence.</summary>
    public Task ReplaceSourceAsync(Source s, CancellationToken ct = default)
    {
        evidence.RecordCheck(s);
        return Task.CompletedTask;
    }

    public Task<List<Claim>> ListClaimsAsync(CancellationToken ct = default) => Task.FromResult(evidence.Claims().OrderBy(c => c.Id).ToList());
    public Task<Claim?> GetClaimAsync(string id, CancellationToken ct = default) => Task.FromResult(evidence.Claims().FirstOrDefault(c => c.Id == id));
    public Task<Claim> SaveClaimAsync(Claim c, string changedBy, string change, string? note = null, CancellationToken ct = default) => throw ReadOnly();
    public Task<List<ClaimRevision>> RevisionsAsync(string claimId, CancellationToken ct = default) => Task.FromResult(new List<ClaimRevision>());

    public Task SetNewerEvidenceAsync(string claimId, List<NewerEvidence> found, CancellationToken ct = default)
    {
        evidence.RecordNewerEvidence(claimId, found);
        return Task.CompletedTask;
    }

    public Task<List<SourceRule>> GlobalRulesAsync(CancellationToken ct = default) => Task.FromResult(LocalJson.Clone(evidence.Bundle.GlobalRules));

    public Task<List<SourceRule>> UserRulesAsync(string userId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.SourceRules.Where(r => r.Scope == RuleScope.User && r.UserId == userId).ToList(), ct);

    public Task InsertRuleAsync(SourceRule r, CancellationToken ct = default) =>
        r.Scope == RuleScope.User ? data.WriteAsync(d => d.SourceRules.Add(LocalJson.Clone(r)), ct) : throw ReadOnly();

    public Task<bool> DeleteRuleAsync(string ruleId, RuleScope scope, string? userId, CancellationToken ct = default) =>
        scope == RuleScope.User
            ? data.WriteAsync(d => d.SourceRules.RemoveAll(r => r.Id == ruleId && r.Scope == scope && r.UserId == userId) == 1, ct)
            : throw ReadOnly();
}

public sealed class LocalProfileStore(LocalDataFile data) : IProfileStore
{
    public Task<List<UserProfile>> ListForOwnerAsync(string ownerId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Profiles.Where(p => p.OwnerId == ownerId).OrderBy(p => p.DisplayName).ToList(), ct);

    public Task<UserProfile?> GetAsync(string id, CancellationToken ct = default) => data.ReadAsync(d => d.Profiles.FirstOrDefault(p => p.Id == id), ct);

    public Task InsertAsync(UserProfile p, CancellationToken ct = default) => data.WriteAsync(d => d.Profiles.Add(LocalJson.Clone(p)), ct);

    public Task ReplaceAsync(UserProfile p, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(p.OwnerId))
            throw new InvalidOperationException($"Profile {p.Id} has no owner; refusing to save it.");
        return data.WriteAsync(d =>
        {
            var i = d.Profiles.FindIndex(x => x.Id == p.Id);
            if (i >= 0) d.Profiles[i] = LocalJson.Clone(p);
        }, ct);
    }
}

public sealed class LocalExerciseStore(LocalEvidence evidence) : IExerciseStore
{
    public Task<List<Exercise>> AllAsync(CancellationToken ct = default) =>
        Task.FromResult(LocalJson.Clone(evidence.Bundle.Exercises).OrderBy(e => e.Name).ToList());
}

public sealed class LocalPlanStore(LocalDataFile data) : IPlanStore
{
    public Task<TrainingPlan?> GetActiveAsync(string userId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Plans.Where(p => p.UserId == userId && p.IsActive).MaxBy(p => p.Version), ct);

    public Task<List<TrainingPlan>> HistoryAsync(string userId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Plans.Where(p => p.UserId == userId).OrderByDescending(p => p.Version).ToList(), ct);

    /// <summary>One write: the new version and the deactivation of older ones are saved together.</summary>
    public Task SaveNewVersionAsync(TrainingPlan plan, CancellationToken ct = default) =>
        data.WriteAsync(d =>
        {
            var mine = d.Plans.Where(p => p.UserId == plan.UserId).ToList();
            plan.Version = (mine.Count == 0 ? 0 : mine.Max(p => p.Version)) + 1;
            plan.IsActive = true;
            foreach (var old in mine) old.IsActive = false;
            d.Plans.Add(LocalJson.Clone(plan));
        }, ct);
}

public sealed class LocalWorkoutStore(LocalDataFile data) : IWorkoutStore
{
    public Task InsertAsync(WorkoutLog w, CancellationToken ct = default) => data.WriteAsync(d => d.Workouts.Add(LocalJson.Clone(w)), ct);

    public Task<List<WorkoutLog>> RecentAsync(string userId, int limit, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Workouts.Where(w => w.UserId == userId).OrderByDescending(w => w.PerformedAtUtc).Take(limit).ToList(), ct);

    public Task<WorkoutLog?> LastForPlanAsync(string userId, string planId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Workouts.Where(w => w.UserId == userId && w.PlanId == planId).MaxBy(w => w.PerformedAtUtc), ct);

    public Task<List<ExerciseSession>> RecentSessionsForExerciseAsync(string userId, string exerciseId, int limit, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Workouts
            .Where(w => w.UserId == userId && w.Exercises.Any(e => e.ExerciseId == exerciseId))
            .OrderByDescending(w => w.PerformedAtUtc)
            .Take(limit)
            .Select(w => new ExerciseSession(w.PerformedAtUtc, w.Exercises.First(e => e.ExerciseId == exerciseId).Sets))
            .ToList(), ct);

    public Task<List<WorkoutLog>> SinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Workouts.Where(w => w.UserId == userId && w.PerformedAtUtc >= sinceUtc).OrderBy(w => w.PerformedAtUtc).ToList(), ct);

    public Task<WorkoutDraft?> GetDraftAsync(string userId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.WorkoutDrafts.FirstOrDefault(x => x.UserId == userId), ct);

    public Task SaveDraftAsync(WorkoutDraft draft, CancellationToken ct = default) =>
        data.WriteAsync(d =>
        {
            d.WorkoutDrafts.RemoveAll(x => x.UserId == draft.UserId);
            d.WorkoutDrafts.Add(LocalJson.Clone(draft));
        }, ct);

    public Task DeleteDraftAsync(string userId, CancellationToken ct = default) =>
        data.WriteAsync(d => d.WorkoutDrafts.RemoveAll(x => x.UserId == userId) > 0, ct);
}

public sealed class LocalBodyweightStore(LocalDataFile data) : IBodyweightStore
{
    public Task UpsertAsync(BodyweightEntry e, CancellationToken ct = default)
    {
        e.DateUtc = DateTime.SpecifyKind(e.DateUtc.Date, DateTimeKind.Utc);
        return data.WriteAsync(d =>
        {
            var existing = d.Bodyweight.FirstOrDefault(x => x.UserId == e.UserId && x.DateUtc == e.DateUtc);
            if (existing is not null) existing.WeightKg = e.WeightKg;
            else d.Bodyweight.Add(LocalJson.Clone(e));
        }, ct);
    }

    public Task<List<BodyweightEntry>> RecentAsync(string userId, int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.Date.AddDays(-days);
        return data.ReadAsync(d => d.Bodyweight.Where(x => x.UserId == userId && x.DateUtc >= since).OrderBy(x => x.DateUtc).ToList(), ct);
    }
}

public sealed class LocalAdjustmentStore(LocalDataFile data) : IAdjustmentStore
{
    public Task InsertAsync(AdjustmentRequest a, CancellationToken ct = default) => data.WriteAsync(d => d.Adjustments.Add(LocalJson.Clone(a)), ct);

    public Task<List<AdjustmentRequest>> ForUserAsync(string userId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Adjustments.Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAtUtc).Take(50).ToList(), ct);

    public Task<List<AdjustmentRequest>> NotesAsync(CancellationToken ct = default) =>
        data.ReadAsync(d => d.Adjustments.Where(a => a.Type == AdjustmentType.Note).OrderByDescending(a => a.CreatedAtUtc).Take(200).ToList(), ct);
}

public sealed class LocalPersonalDataStore(LocalDataFile data) : IPersonalDataStore
{
    public Task<ProfileData?> ExportProfileAsync(string profileId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.Profiles.FirstOrDefault(p => p.Id == profileId) is { } profile
            ? new ProfileData(profile,
                d.Plans.Where(x => x.UserId == profileId).ToList(),
                d.Workouts.Where(x => x.UserId == profileId).ToList(),
                d.Bodyweight.Where(x => x.UserId == profileId).ToList(),
                d.Adjustments.Where(x => x.UserId == profileId).ToList(),
                d.SourceRules.Where(x => x.UserId == profileId).ToList())
            : null, ct);

    /// <summary>One write, so a profile is never left half-deleted.</summary>
    public Task DeleteProfileAsync(string profileId, CancellationToken ct = default) =>
        data.WriteAsync(d =>
        {
            d.Plans.RemoveAll(x => x.UserId == profileId);
            d.Workouts.RemoveAll(x => x.UserId == profileId);
            d.Bodyweight.RemoveAll(x => x.UserId == profileId);
            d.Adjustments.RemoveAll(x => x.UserId == profileId);
            d.SourceRules.RemoveAll(x => x.UserId == profileId);
            d.WorkoutDrafts.RemoveAll(x => x.UserId == profileId);
            if (d.Settings.ActiveProfileId == profileId) d.Settings.ActiveProfileId = null;
            d.Profiles.RemoveAll(x => x.Id == profileId);
        }, ct);
}
