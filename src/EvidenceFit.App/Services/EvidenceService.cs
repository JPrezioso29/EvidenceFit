using EvidenceFit.App.Contracts;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Stores;

namespace EvidenceFit.App.Services;

public sealed record SourceWithTrust(Source Source, TrustDecision Trust);

/// <param name="Review">Where the claim is in its re-review schedule (ADR-016).</param>
public sealed record ClaimWithStatus(Claim Claim, bool IsSupported, string? Reason, IReadOnlyList<CitationView> TrustedCitations, IReadOnlyList<ExcludedCitation> ExcludedCitations, ReviewStatus Review);

/// <summary>
/// The person's view of the evidence: every source with whether it is trusted FOR THIS PROFILE and why, every claim
/// with whether it is currently usable, and the profile's own whitelist/blacklist rules. Shared by the desktop
/// app's EvidenceController and the Android app's request router.
/// </summary>
public sealed class EvidenceService(IEvidenceStore store)
{
    public async Task<List<SourceWithTrust>> SourcesAsync(string profileId, CancellationToken ct)
    {
        var ctx = await store.LoadContextAsync(profileId, ct);
        return ctx.Sources.OrderBy(s => s.Title).Select(s => new SourceWithTrust(s, ctx.Trust(s))).ToList();
    }

    public async Task<List<ClaimWithStatus>> ClaimsAsync(string profileId, CancellationToken ct)
    {
        var ctx = await store.LoadContextAsync(profileId, ct);
        return ctx.Claims.Where(c => c.Status != ClaimStatus.Retired).OrderBy(c => c.Id).Select(c =>
        {
            var check = ctx.Check(c.Id);
            return new ClaimWithStatus(c, check.IsSupported, check.Reason, check.TrustedCitations, check.ExcludedCitations, ctx.ReviewOf(c));
        }).ToList();
    }

    public Task<List<SourceRule>> RulesAsync(string profileId, CancellationToken ct) => store.UserRulesAsync(profileId, ct);

    /// <summary>Adds one of the profile's own rules, or returns the reason it was refused.</summary>
    public async Task<(SourceRule? Rule, string? Error)> AddRuleAsync(string profileId, RuleInput input, CancellationToken ct)
    {
        var (rule, error) = await SourceRules.BuildAsync(input, RuleScope.User, profileId, $"user:{profileId}", store, ct);
        if (rule is null) return (null, error);
        await store.InsertRuleAsync(rule, ct);
        return (rule, null);
    }

    /// <summary>False when the profile has no such rule.</summary>
    public Task<bool> DeleteRuleAsync(string profileId, string ruleId, CancellationToken ct) =>
        store.DeleteRuleAsync(ruleId, RuleScope.User, profileId, ct);
}

/// <summary>Rule validation shared by the profile's own rules and the developer's global rules.</summary>
public static class SourceRules
{
    public static async Task<(SourceRule? Rule, string? Error)> BuildAsync(RuleInput input, RuleScope scope, string? userId, string createdBy, IEvidenceStore store, CancellationToken ct)
    {
        var value = input.Value.Trim();
        switch (input.Target)
        {
            case RuleTarget.Source when await store.GetSourceAsync(value, ct) is null:
                return (null, "Unknown source id.");
            case RuleTarget.EvidenceType when !Enum.TryParse<EvidenceType>(value, ignoreCase: true, out _):
                return (null, $"Evidence type must be one of: {string.Join(", ", Enum.GetNames<EvidenceType>())}.");
            case RuleTarget.Domain:
                value = value.ToLowerInvariant().Replace("https://", "").Replace("http://", "").TrimEnd('/');
                if (value.StartsWith("www.")) value = value[4..];
                if (value.Contains('/') || !value.Contains('.')) return (null, "Enter a domain such as example.com.");
                break;
        }

        return (new SourceRule
        {
            Scope = scope,
            UserId = userId,
            Target = input.Target,
            Value = value,
            Action = input.Action,
            Reason = input.Reason.Trim(),
            CreatedBy = createdBy,
        }, null);
    }
}
