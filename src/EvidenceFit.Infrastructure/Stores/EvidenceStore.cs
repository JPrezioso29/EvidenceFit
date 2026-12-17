using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Mongo;
using MongoDB.Driver;

namespace EvidenceFit.Infrastructure.Stores;

/// <summary>
/// Reads and writes sources, claims and whitelist/blacklist rules, and builds the per-request
/// <see cref="EvidenceContext"/> the engines use.
/// </summary>
public sealed class MongoEvidenceStore(MongoContext db, Microsoft.Extensions.Options.IOptions<ReviewPolicy> review) : IEvidenceStore
{
    /// <summary>
    /// Loads everything needed to answer "is this claim supported for this user?". The evidence base is small
    /// (hundreds of documents), so loading it whole per request is simpler and fast enough; if it grows large,
    /// cache sources/claims/global rules in memory and invalidate on admin writes.
    /// </summary>
    public async Task<EvidenceContext> LoadContextAsync(string? userId, CancellationToken ct = default)
    {
        var sources = await db.Sources.Find(FilterDefinition<Source>.Empty).ToListAsync(ct);
        var claims = await db.Claims.Find(FilterDefinition<Claim>.Empty).ToListAsync(ct);
        var global = await GlobalRulesAsync(ct);
        var user = userId is null ? [] : await UserRulesAsync(userId, ct);
        return new EvidenceContext(sources, claims, global, user, review.Value);
    }

    // ----- Sources -----
    public Task<List<Source>> ListSourcesAsync(CancellationToken ct = default) =>
        db.Sources.Find(FilterDefinition<Source>.Empty).SortBy(s => s.Title).ToListAsync(ct);

    public async Task<Source?> GetSourceAsync(string id, CancellationToken ct = default) =>
        await db.Sources.Find(s => s.Id == id).FirstOrDefaultAsync(ct);

    public async Task<Source?> GetSourceByPmidAsync(string pmid, CancellationToken ct = default) =>
        await db.Sources.Find(s => s.Pmid == pmid).FirstOrDefaultAsync(ct);

    public Task InsertSourceAsync(Source s, CancellationToken ct = default) => db.Sources.InsertOneAsync(s, cancellationToken: ct);

    public Task ReplaceSourceAsync(Source s, CancellationToken ct = default) =>
        db.Sources.ReplaceOneAsync(x => x.Id == s.Id, s, cancellationToken: ct);

    // ----- Claims -----
    public Task<List<Claim>> ListClaimsAsync(CancellationToken ct = default) =>
        db.Claims.Find(FilterDefinition<Claim>.Empty).SortBy(c => c.Id).ToListAsync(ct);

    public async Task<Claim?> GetClaimAsync(string id, CancellationToken ct = default) =>
        await db.Claims.Find(c => c.Id == id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Saves a claim and appends its revision: the claim's version goes up by one and a snapshot of exactly what
    /// was saved, with who and why, is kept forever in <c>claimRevisions</c>. All claim writes go through here.
    /// </summary>
    public async Task<Claim> SaveClaimAsync(Claim c, string changedBy, string change, string? note = null, CancellationToken ct = default)
    {
        var current = await GetClaimAsync(c.Id, ct);
        c.Version = (current?.Version ?? 0) + 1;
        await db.Claims.ReplaceOneAsync(x => x.Id == c.Id, c, new ReplaceOptions { IsUpsert = true }, ct);
        await db.ClaimRevisions.InsertOneAsync(new ClaimRevision
        {
            ClaimId = c.Id, Version = c.Version, Change = change, ChangedBy = changedBy, Note = note, Snapshot = c,
        }, cancellationToken: ct);
        return c;
    }

    /// <summary>Every saved version of a claim, newest first.</summary>
    public Task<List<ClaimRevision>> RevisionsAsync(string claimId, CancellationToken ct = default) =>
        db.ClaimRevisions.Find(r => r.ClaimId == claimId).SortByDescending(r => r.Version).ToListAsync(ct);

    /// <summary>Records newer reviews found by the daily check. Metadata only: no new version, no revision.</summary>
    public Task SetNewerEvidenceAsync(string claimId, List<NewerEvidence> found, CancellationToken ct = default) =>
        db.Claims.UpdateOneAsync(x => x.Id == claimId, Builders<Claim>.Update.Set(x => x.NewerEvidence, found), cancellationToken: ct);

    // ----- Rules -----
    public Task<List<SourceRule>> GlobalRulesAsync(CancellationToken ct = default) =>
        db.SourceRules.Find(r => r.Scope == RuleScope.Global).ToListAsync(ct);

    public Task<List<SourceRule>> UserRulesAsync(string userId, CancellationToken ct = default) =>
        db.SourceRules.Find(r => r.Scope == RuleScope.User && r.UserId == userId).ToListAsync(ct);

    public Task InsertRuleAsync(SourceRule r, CancellationToken ct = default) => db.SourceRules.InsertOneAsync(r, cancellationToken: ct);

    /// <summary>Deletes a rule only if it belongs to the given scope (and user), so a user can never delete a developer rule.</summary>
    public async Task<bool> DeleteRuleAsync(string ruleId, RuleScope scope, string? userId, CancellationToken ct = default)
    {
        var result = await db.SourceRules.DeleteOneAsync(r => r.Id == ruleId && r.Scope == scope && r.UserId == userId, ct);
        return result.DeletedCount == 1;
    }
}

/// <summary>The exercise catalog, seeded and edited with the evidence.</summary>
public sealed class MongoExerciseStore(MongoContext db) : IExerciseStore
{
    public Task<List<Exercise>> AllAsync(CancellationToken ct = default) =>
        db.Exercises.Find(FilterDefinition<Exercise>.Empty).SortBy(e => e.Name).ToListAsync(ct);
}
