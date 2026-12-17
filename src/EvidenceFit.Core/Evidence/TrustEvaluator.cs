namespace EvidenceFit.Core.Evidence;

/// <summary>The outcome of evaluating one source for one user, with a human-readable reason.</summary>
public sealed record TrustDecision(bool IsTrusted, string Reason, string? DecidingRuleId);

/// <summary>
/// Decides whether a source may back advice for a given user. This is the single place that defines trust.
///
/// Precedence, first match wins (safety first: when in doubt, distrust):
/// <list type="number">
///   <item>Source is not <see cref="VerificationStatus.Verified"/> (including retracted or flagged papers): untrusted.</item>
///   <item>A global (developer) blacklist rule matches: untrusted. Users cannot override this.</item>
///   <item>A user blacklist rule matches: untrusted for that user.</item>
///   <item>A global or user whitelist rule matches: trusted.</item>
///   <item>Otherwise: untrusted. Sources are distrusted until someone whitelists them.</item>
/// </list>
/// Blacklists beat whitelists at every level, because the product rule is "better no answer than a wrong one".
/// </summary>
public static class TrustEvaluator
{
    public static TrustDecision Evaluate(Source source, IEnumerable<SourceRule> globalRules, IEnumerable<SourceRule> userRules)
    {
        // Retracted or flagged research is never trusted, whatever any whitelist says.
        if (source.Verification == VerificationStatus.Retracted)
            return new(false, "This paper has been retracted, so it is never used.", null);
        if (source.Verification == VerificationStatus.ExpressionOfConcern)
            return new(false, "The journal has published an expression of concern about this paper, so it is not used.", null);
        if (source.Verification != VerificationStatus.Verified)
            return new(false, $"Source is not verified (status: {source.Verification}).", null);

        var global = globalRules as IReadOnlyCollection<SourceRule> ?? globalRules.ToList();
        var user = userRules as IReadOnlyCollection<SourceRule> ?? userRules.ToList();

        var globalBlock = global.FirstOrDefault(r => r.Action == RuleAction.Blacklist && r.Matches(source));
        if (globalBlock is not null)
            return new(false, $"Blacklisted by the developer: {globalBlock.Reason}", globalBlock.Id);

        var userBlock = user.FirstOrDefault(r => r.Action == RuleAction.Blacklist && r.Matches(source));
        if (userBlock is not null)
            return new(false, $"Blacklisted by you: {userBlock.Reason}", userBlock.Id);

        var allow = user.FirstOrDefault(r => r.Action == RuleAction.Whitelist && r.Matches(source))
                    ?? global.FirstOrDefault(r => r.Action == RuleAction.Whitelist && r.Matches(source));
        if (allow is not null)
            return new(true, allow.Scope == RuleScope.User ? "Whitelisted by you." : "Whitelisted by the developer.", allow.Id);

        return new(false, "Not whitelisted. Sources are untrusted until the developer or you whitelist them.", null);
    }
}
