using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Mongo;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace EvidenceFit.Infrastructure.Seed;

/// <summary>
/// Inserts the seed exercises, sources, claims and developer whitelist rules on startup.
///
/// Insert-if-missing only: it never overwrites a document that already exists. Once a developer edits a claim
/// or blacklists a seed source in the admin page, restarting the app will not undo that decision.
/// To pick up a changed seed claim, delete it in the database (or edit it in the admin page).
/// </summary>
public sealed class DatabaseSeeder(MongoContext db, ILogger<DatabaseSeeder> log)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var exercises = (await InsertMissingAsync(db.Exercises, SeedExercises.All, e => e.Id, ct)).Count;
        var newSources = await InsertMissingAsync(db.Sources, SeedSources.All, s => s.Id, ct);
        var claims = (await InsertMissingAsync(db.Claims, SeedClaims.All, c => c.Id, ct)).Count;
        await RecordFirstRevisionsAsync(ct);
        await WhitelistReviewTypesOnceAsync(ct);

        // Databases seeded before search terms existed: fill in the seed claims' terms where none is set.
        // Metadata only, so no new revision; a developer's own term (or an explicit edit) is never replaced.
        foreach (var seed in SeedClaims.All.Where(c => c.ReviewSearchTerm is not null))
            await db.Claims.UpdateOneAsync(c => c.Id == seed.Id && c.ReviewSearchTerm == null,
                Builders<Claim>.Update.Set(c => c.ReviewSearchTerm, seed.ReviewSearchTerm), cancellationToken: ct);

        // A seed source is whitelisted globally only at the moment it is first inserted. If the developer later
        // removes that whitelist rule or blacklists the source, a restart does not bring the whitelist back.
        var rulesToAdd = newSources
            .Select(s => new SourceRule
            {
                Scope = RuleScope.Global,
                Target = RuleTarget.Source,
                Value = s.Id,
                Action = RuleAction.Whitelist,
                Reason = "Peer-reviewed seed source, reviewed by the developer.",
                CreatedBy = "seed",
                CreatedAtUtc = SeedSources.VerifiedOn,
            })
            .ToList();
        if (rulesToAdd.Count > 0) await db.SourceRules.InsertManyAsync(rulesToAdd, cancellationToken: ct);

        log.LogInformation("Seed: {Exercises} exercises, {Sources} sources, {Claims} claims, {Rules} whitelist rules inserted",
            exercises, newSources.Count, claims, rulesToAdd.Count);
    }

    /// <summary>
    /// Study types trusted without whitelisting papers one by one (ADR-018). PubMed verification still applies
    /// (a retracted or mismatched paper is never trusted), any blacklist still wins, and a paper only affects
    /// advice through a claim that cites it.
    /// </summary>
    public static readonly EvidenceType[] TrustedReviewTypes = [EvidenceType.MetaAnalysis, EvidenceType.SystematicReview, EvidenceType.PositionStand];

    /// <summary>
    /// Adds the global whitelist rules for <see cref="TrustedReviewTypes"/> once per database. A marker records that
    /// it was done, so a developer who removes one of these rules does not see it come back on the next restart.
    /// </summary>
    private async Task WhitelistReviewTypesOnceAsync(CancellationToken ct)
    {
        const string marker = "whitelist-review-types-v1";
        if (await db.SeedMarkers.Find(new MongoDB.Bson.BsonDocument("_id", marker)).AnyAsync(ct)) return;

        var existing = await db.SourceRules.Find(r => r.Scope == RuleScope.Global && r.Target == RuleTarget.EvidenceType).ToListAsync(ct);
        var rules = TrustedReviewTypes
            .Where(t => !existing.Any(r => string.Equals(r.Value, t.ToString(), StringComparison.OrdinalIgnoreCase)))
            .Select(t => new SourceRule
            {
                Scope = RuleScope.Global,
                Target = RuleTarget.EvidenceType,
                Value = t.ToString(),
                Action = RuleAction.Whitelist,
                Reason = "PubMed-verified reviews of this type are trusted without one-by-one approval (ADR-018).",
                CreatedBy = "seed",
                CreatedAtUtc = DateTime.UtcNow,
            })
            .ToList();
        if (rules.Count > 0) await db.SourceRules.InsertManyAsync(rules, cancellationToken: ct);
        try
        {
            await db.SeedMarkers.InsertOneAsync(new MongoDB.Bson.BsonDocument { { "_id", marker }, { "doneAtUtc", DateTime.UtcNow } }, cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Another instance finished first.
        }
        log.LogInformation("Seed: whitelisted study types {Types}", string.Join(", ", rules.Select(r => r.Value)));
    }

    /// <summary>
    /// Gives every claim without a version (new seed claims, and claims from before revision history existed)
    /// its version 1 in <c>claimRevisions</c>, so each claim's approval record starts from what it says now.
    /// </summary>
    private async Task RecordFirstRevisionsAsync(CancellationToken ct)
    {
        var seedIds = SeedClaims.All.Select(c => c.Id).ToHashSet();
        // Claims saved before versions existed have no "version" field at all, which an equality filter on 0 misses.
        var unversioned = Builders<Claim>.Filter.Or(
            Builders<Claim>.Filter.Eq(c => c.Version, 0),
            Builders<Claim>.Filter.Exists(c => c.Version, false));
        foreach (var claim in await db.Claims.Find(unversioned).ToListAsync(ct))
        {
            claim.Version = 1;
            var revision = new ClaimRevision
            {
                ClaimId = claim.Id,
                Version = 1,
                Change = seedIds.Contains(claim.Id) ? ClaimChange.Seeded : ClaimChange.Recorded,
                ChangedBy = claim.ReviewedBy ?? "seed",
                ChangedAtUtc = claim.ReviewedAtUtc ?? DateTime.UtcNow,
                Snapshot = claim,
            };
            try
            {
                await db.ClaimRevisions.InsertOneAsync(revision, cancellationToken: ct);
            }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                // Another instance recorded it first.
            }
            await db.Claims.UpdateOneAsync(Builders<Claim>.Filter.Eq(c => c.Id, claim.Id) & unversioned,
                Builders<Claim>.Update.Set(c => c.Version, 1), cancellationToken: ct);
        }
    }

    private static async Task<List<T>> InsertMissingAsync<T>(IMongoCollection<T> collection, IReadOnlyList<T> items, Func<T, string> id, CancellationToken ct)
    {
        var existing = (await collection.Find(FilterDefinition<T>.Empty)
                .Project(Builders<T>.Projection.Include("_id")).ToListAsync(ct))
            .Select(d => d["_id"].AsString)
            .ToHashSet();
        var missing = items.Where(i => !existing.Contains(id(i))).ToList();
        if (missing.Count > 0) await collection.InsertManyAsync(missing, cancellationToken: ct);
        return missing;
    }
}

