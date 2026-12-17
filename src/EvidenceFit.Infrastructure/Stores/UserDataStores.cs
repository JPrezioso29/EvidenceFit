using EvidenceFit.Core.Nutrition;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Mongo;
using MongoDB.Driver;

namespace EvidenceFit.Infrastructure.Stores;

// Thin data-access classes, one per collection. They hold no business rules: those live in EvidenceFit.Core
// and in the API's services. Keeping them thin means a developer can read any of them in a minute.

public sealed class MongoProfileStore(MongoContext db) : IProfileStore
{
    /// <summary>The profiles one account owns. There is deliberately no "list every profile" method.</summary>
    public Task<List<UserProfile>> ListForOwnerAsync(string ownerId, CancellationToken ct = default) =>
        db.Profiles.Find(p => p.OwnerId == ownerId).SortBy(p => p.DisplayName).ToListAsync(ct);

    public async Task<UserProfile?> GetAsync(string id, CancellationToken ct = default) =>
        await db.Profiles.Find(p => p.Id == id).FirstOrDefaultAsync(ct);

    public Task InsertAsync(UserProfile p, CancellationToken ct = default) => db.Profiles.InsertOneAsync(p, cancellationToken: ct);

    public Task ReplaceAsync(UserProfile p, CancellationToken ct = default)
    {
        // Saving a profile without its owner would lock its owner out of it. Fail loudly instead.
        if (string.IsNullOrEmpty(p.OwnerId))
            throw new InvalidOperationException($"Profile {p.Id} has no owner; refusing to save it.");
        return db.Profiles.ReplaceOneAsync(x => x.Id == p.Id, p, cancellationToken: ct);
    }
}

public sealed class MongoExerciseStore(MongoContext db) : IExerciseStore
{
    public Task<List<Exercise>> AllAsync(CancellationToken ct = default) =>
        db.Exercises.Find(FilterDefinition<Exercise>.Empty).SortBy(e => e.Name).ToListAsync(ct);
}

public sealed class MongoPlanStore(MongoContext db) : IPlanStore
{
    public async Task<TrainingPlan?> GetActiveAsync(string userId, CancellationToken ct = default) =>
        await db.Plans.Find(p => p.UserId == userId && p.IsActive).SortByDescending(p => p.Version).FirstOrDefaultAsync(ct);

    public Task<List<TrainingPlan>> HistoryAsync(string userId, CancellationToken ct = default) =>
        db.Plans.Find(p => p.UserId == userId).SortByDescending(p => p.Version).ToListAsync(ct);

    /// <summary>
    /// Saves a plan as the user's new active version and deactivates older ones.
    /// Insert first, then deactivate: if the process dies in between, the user has two active plans and
    /// <see cref="GetActiveAsync"/> still returns the newest, which is the correct one. (A standalone MongoDB
    /// has no multi-document transactions, so the order is chosen to fail safe.)
    /// </summary>
    public async Task SaveNewVersionAsync(TrainingPlan plan, CancellationToken ct = default)
    {
        var latest = await db.Plans.Find(p => p.UserId == plan.UserId).SortByDescending(p => p.Version).FirstOrDefaultAsync(ct);
        plan.Version = (latest?.Version ?? 0) + 1;
        plan.IsActive = true;
        await db.Plans.InsertOneAsync(plan, cancellationToken: ct);
        await db.Plans.UpdateManyAsync(p => p.UserId == plan.UserId && p.Id != plan.Id,
            Builders<TrainingPlan>.Update.Set(p => p.IsActive, false), cancellationToken: ct);
    }
}

public sealed class MongoWorkoutStore(MongoContext db) : IWorkoutStore
{
    public Task InsertAsync(WorkoutLog w, CancellationToken ct = default) => db.Workouts.InsertOneAsync(w, cancellationToken: ct);

    public Task<List<WorkoutLog>> RecentAsync(string userId, int limit, CancellationToken ct = default) =>
        db.Workouts.Find(w => w.UserId == userId).SortByDescending(w => w.PerformedAtUtc).Limit(limit).ToListAsync(ct);

    public async Task<WorkoutLog?> LastForPlanAsync(string userId, string planId, CancellationToken ct = default) =>
        await db.Workouts.Find(w => w.UserId == userId && w.PlanId == planId).SortByDescending(w => w.PerformedAtUtc).FirstOrDefaultAsync(ct);

    /// <summary>
    /// The latest sessions of one exercise, newest first, from any plan version (so progress carries over when a
    /// plan is adjusted). The newest drives the next load; the rest feed stall detection.
    /// </summary>
    public async Task<List<ExerciseSession>> RecentSessionsForExerciseAsync(string userId, string exerciseId, int limit, CancellationToken ct = default)
    {
        var logs = await db.Workouts
            .Find(w => w.UserId == userId && w.Exercises.Any(e => e.ExerciseId == exerciseId))
            .SortByDescending(w => w.PerformedAtUtc)
            .Limit(limit)
            .ToListAsync(ct);
        return logs.Select(w => new ExerciseSession(w.PerformedAtUtc, w.Exercises.First(e => e.ExerciseId == exerciseId).Sets)).ToList();
    }

    /// <summary>Every workout of a profile since a date, oldest first. Used for progress charts.</summary>
    public Task<List<WorkoutLog>> SinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default) =>
        db.Workouts.Find(w => w.UserId == userId && w.PerformedAtUtc >= sinceUtc).SortBy(w => w.PerformedAtUtc).ToListAsync(ct);
}

public sealed class MongoBodyweightStore(MongoContext db) : IBodyweightStore
{
    /// <summary>One entry per user per day; logging again on the same day replaces it.</summary>
    public Task UpsertAsync(BodyweightEntry e, CancellationToken ct = default)
    {
        e.DateUtc = DateTime.SpecifyKind(e.DateUtc.Date, DateTimeKind.Utc);
        return db.Bodyweight.UpdateOneAsync(
            x => x.UserId == e.UserId && x.DateUtc == e.DateUtc,
            Builders<BodyweightEntry>.Update
                .Set(x => x.WeightKg, e.WeightKg)
                .SetOnInsert(x => x.Id, e.Id),
            new UpdateOptions { IsUpsert = true }, ct);
    }

    public Task<List<BodyweightEntry>> RecentAsync(string userId, int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.Date.AddDays(-days);
        return db.Bodyweight.Find(x => x.UserId == userId && x.DateUtc >= since).SortBy(x => x.DateUtc).ToListAsync(ct);
    }
}

public sealed class MongoAdjustmentStore(MongoContext db) : IAdjustmentStore
{
    public Task InsertAsync(AdjustmentRequest a, CancellationToken ct = default) => db.Adjustments.InsertOneAsync(a, cancellationToken: ct);

    public Task<List<AdjustmentRequest>> ForUserAsync(string userId, CancellationToken ct = default) =>
        db.Adjustments.Find(a => a.UserId == userId).SortByDescending(a => a.CreatedAtUtc).Limit(50).ToListAsync(ct);

    /// <summary>Free-text notes from all users, for the developer to review in the admin page.</summary>
    public Task<List<AdjustmentRequest>> NotesAsync(CancellationToken ct = default) =>
        db.Adjustments.Find(a => a.Type == AdjustmentType.Note).SortByDescending(a => a.CreatedAtUtc).Limit(200).ToListAsync(ct);
}
