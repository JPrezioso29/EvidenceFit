using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Nutrition;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Mongo;
using MongoDB.Driver;

namespace EvidenceFit.Infrastructure.Stores;

/// <summary>Everything stored about one training profile, as exported.</summary>
public sealed record ProfileData(
    UserProfile Profile,
    List<TrainingPlan> Plans,
    List<WorkoutLog> Workouts,
    List<BodyweightEntry> Bodyweight,
    List<AdjustmentRequest> Adjustments,
    List<SourceRule> SourceRules);

/// <summary>
/// The single list of where a profile's personal data lives. Export and deletion both go through here, so they
/// cannot drift apart. <b>When you add a collection that stores per-profile data, add it to both methods</b>
/// (and to the test that checks deletion).
///
/// Not stored per profile, so not included: the shared evidence base (sources, claims, global rules) and the
/// exercise catalog. The sign-in account itself (collection <c>users</c>) is handled by AccountController.
/// </summary>
public sealed class MongoPersonalDataStore(MongoContext db) : IPersonalDataStore
{
    public async Task<ProfileData?> ExportProfileAsync(string profileId, CancellationToken ct = default)
    {
        var profile = await db.Profiles.Find(p => p.Id == profileId).FirstOrDefaultAsync(ct);
        if (profile is null) return null;
        return new(
            profile,
            await db.Plans.Find(x => x.UserId == profileId).SortBy(x => x.Version).ToListAsync(ct),
            await db.Workouts.Find(x => x.UserId == profileId).SortBy(x => x.PerformedAtUtc).ToListAsync(ct),
            await db.Bodyweight.Find(x => x.UserId == profileId).SortBy(x => x.DateUtc).ToListAsync(ct),
            await db.Adjustments.Find(x => x.UserId == profileId).SortBy(x => x.CreatedAtUtc).ToListAsync(ct),
            await db.SourceRules.Find(x => x.Scope == RuleScope.User && x.UserId == profileId).ToListAsync(ct));
    }

    /// <summary>
    /// Permanently deletes a profile and everything under it. The profile document goes last, so if a step fails
    /// the profile still exists and the user can simply try again (every step is safe to repeat).
    /// MongoDB without a replica set has no multi-collection transactions, which is why this is ordered rather
    /// than transactional.
    /// </summary>
    public async Task DeleteProfileAsync(string profileId, CancellationToken ct = default)
    {
        await db.Plans.DeleteManyAsync(x => x.UserId == profileId, ct);
        await db.Workouts.DeleteManyAsync(x => x.UserId == profileId, ct);
        await db.Bodyweight.DeleteManyAsync(x => x.UserId == profileId, ct);
        await db.Adjustments.DeleteManyAsync(x => x.UserId == profileId, ct);
        await db.SourceRules.DeleteManyAsync(x => x.Scope == RuleScope.User && x.UserId == profileId, ct);
        await db.Profiles.DeleteOneAsync(x => x.Id == profileId, ct);
    }
}
