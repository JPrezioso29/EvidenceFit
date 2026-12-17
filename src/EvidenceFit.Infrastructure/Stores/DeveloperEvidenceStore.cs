using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Infrastructure.Stores;

/// <summary>
/// The developer's evidence store (ADR-022): everything shared (sources, claims, developer rules) in MongoDB, as
/// before, but a person's own whitelist and blacklist in the data file with the rest of their personal data, as in
/// the installed app. So backup, restore and "delete profile" behave identically on the developer's PC and on a
/// user's device, and MongoDB never holds anything personal.
/// </summary>
public sealed class DeveloperEvidenceStore(MongoEvidenceStore mongo, LocalDataFile data, IOptions<ReviewPolicy> review) : IEvidenceStore
{
    public async Task<EvidenceContext> LoadContextAsync(string? userId, CancellationToken ct = default)
    {
        var user = userId is null ? [] : await UserRulesAsync(userId, ct);
        return new EvidenceContext(await mongo.ListSourcesAsync(ct), await mongo.ListClaimsAsync(ct), await mongo.GlobalRulesAsync(ct), user, review.Value);
    }

    public Task<List<Source>> ListSourcesAsync(CancellationToken ct = default) => mongo.ListSourcesAsync(ct);
    public Task<Source?> GetSourceAsync(string id, CancellationToken ct = default) => mongo.GetSourceAsync(id, ct);
    public Task<Source?> GetSourceByPmidAsync(string pmid, CancellationToken ct = default) => mongo.GetSourceByPmidAsync(pmid, ct);
    public Task InsertSourceAsync(Source s, CancellationToken ct = default) => mongo.InsertSourceAsync(s, ct);
    public Task ReplaceSourceAsync(Source s, CancellationToken ct = default) => mongo.ReplaceSourceAsync(s, ct);

    public Task<List<Claim>> ListClaimsAsync(CancellationToken ct = default) => mongo.ListClaimsAsync(ct);
    public Task<Claim?> GetClaimAsync(string id, CancellationToken ct = default) => mongo.GetClaimAsync(id, ct);
    public Task<Claim> SaveClaimAsync(Claim c, string changedBy, string change, string? note = null, CancellationToken ct = default) =>
        mongo.SaveClaimAsync(c, changedBy, change, note, ct);
    public Task<List<ClaimRevision>> RevisionsAsync(string claimId, CancellationToken ct = default) => mongo.RevisionsAsync(claimId, ct);
    public Task SetNewerEvidenceAsync(string claimId, List<NewerEvidence> found, CancellationToken ct = default) =>
        mongo.SetNewerEvidenceAsync(claimId, found, ct);

    public Task<List<SourceRule>> GlobalRulesAsync(CancellationToken ct = default) => mongo.GlobalRulesAsync(ct);

    public Task<List<SourceRule>> UserRulesAsync(string userId, CancellationToken ct = default) =>
        data.ReadAsync(d => d.SourceRules.Where(r => r.Scope == RuleScope.User && r.UserId == userId).ToList(), ct);

    public Task InsertRuleAsync(SourceRule r, CancellationToken ct = default) =>
        r.Scope == RuleScope.User ? data.WriteAsync(d => d.SourceRules.Add(LocalJson.Clone(r)), ct) : mongo.InsertRuleAsync(r, ct);

    public Task<bool> DeleteRuleAsync(string ruleId, RuleScope scope, string? userId, CancellationToken ct = default) =>
        scope == RuleScope.User
            ? data.WriteAsync(d => d.SourceRules.RemoveAll(r => r.Id == ruleId && r.Scope == scope && r.UserId == userId) == 1, ct)
            : mongo.DeleteRuleAsync(ruleId, scope, userId, ct);
}
