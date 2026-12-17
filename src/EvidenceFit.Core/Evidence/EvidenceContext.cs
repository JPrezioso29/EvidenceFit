namespace EvidenceFit.Core.Evidence;

/// <summary>A citation as shown to users: enough to find and read the source.</summary>
public sealed record CitationView(
    string SourceId,
    string Title,
    string Authors,
    string Journal,
    int? Year,
    string Url,
    string? Pmid,
    string? Doi,
    string EvidenceType,
    string Locator);

/// <summary>A citation that was left out, and why. Shown so users can see the effect of their blacklists.</summary>
public sealed record ExcludedCitation(string SourceId, string Title, string Reason);

/// <summary>
/// The result of asking "may this claim be used for this user right now?".
/// <see cref="IsSupported"/> is true only when the claim exists, is approved, is not overdue for re-review, none of its sources is retracted
/// or flagged, and at least one of its sources is trusted. <see cref="TrustedCitations"/> lists ONLY the trusted sources.
/// </summary>
public sealed record EvidenceCheck(
    string ClaimId,
    bool IsSupported,
    Claim? Claim,
    IReadOnlyList<CitationView> TrustedCitations,
    IReadOnlyList<ExcludedCitation> ExcludedCitations,
    string? Reason)
{
    /// <summary>Reads a numeric parameter. Returns false when the claim is unsupported or the parameter is missing.</summary>
    public bool TryParam(string name, out double value)
    {
        value = 0;
        return IsSupported && Claim is not null && Claim.Parameters.TryGetValue(name, out value);
    }

    public double Param(string name) => TryParam(name, out var v)
        ? v
        : throw new InvalidOperationException($"Claim '{ClaimId}' has no usable parameter '{name}'.");
}

/// <summary>
/// The evidence gate. Holds one in-memory snapshot of sources, claims and the rules that apply to one user,
/// and answers <see cref="Check"/> for any claim. Every engine receives one of these; none of them reads
/// MongoDB directly, which keeps them pure and unit-testable.
///
/// A new context is built per request (see <c>EvidenceStore.LoadContextAsync</c>), so whitelist/blacklist
/// changes take effect on the very next request, including for plans that were generated earlier.
/// </summary>
public sealed class EvidenceContext
{
    private readonly Dictionary<string, Source> _sources;
    private readonly Dictionary<string, Claim> _claims;
    private readonly List<SourceRule> _globalRules;
    private readonly List<SourceRule> _userRules;

    private readonly ReviewPolicy? _review;
    private readonly DateTime _nowUtc;

    /// <param name="review">Re-review schedule. Null (as in most unit tests) means claims never expire.</param>
    /// <param name="nowUtc">The time to judge review dates against; defaults to now.</param>
    public EvidenceContext(IEnumerable<Source> sources, IEnumerable<Claim> claims,
        IEnumerable<SourceRule> globalRules, IEnumerable<SourceRule> userRules,
        ReviewPolicy? review = null, DateTime? nowUtc = null)
    {
        _review = review;
        _nowUtc = nowUtc ?? DateTime.UtcNow;
        _sources = sources.ToDictionary(s => s.Id);
        _claims = claims.ToDictionary(c => c.Id);
        _globalRules = globalRules.ToList();
        _userRules = userRules.ToList();
    }

    public IEnumerable<Source> Sources => _sources.Values;
    public IEnumerable<Claim> Claims => _claims.Values;

    /// <summary>Review status for display. Without a policy, approved claims are always Current.</summary>
    public ReviewStatus ReviewOf(Claim claim) =>
        _review is null ? new(claim.Status == ClaimStatus.Approved ? ReviewState.Current : ReviewState.NotApplicable, null, null)
            : ClaimReview.Status(claim, _review, _nowUtc);

    public TrustDecision Trust(Source source) => TrustEvaluator.Evaluate(source, _globalRules, _userRules);

    public EvidenceCheck Check(string claimId)
    {
        if (!_claims.TryGetValue(claimId, out var claim))
            return Unsupported(claimId, null, "No evidence on file for this topic.");

        if (claim.Status != ClaimStatus.Approved)
            return Unsupported(claimId, claim, $"The evidence for this topic is not approved for use (status: {claim.Status}).");

        // Evidence ages: an approved claim that has gone unreviewed far past its schedule is withheld.
        if (_review is not null && ClaimReview.Status(claim, _review, _nowUtc).State == ReviewState.Overdue)
            return Unsupported(claimId, claim, "The evidence for this topic is overdue for its scheduled re-review, so it is withheld until a reviewer re-checks it.");


        var trusted = new List<CitationView>();
        var excluded = new List<ExcludedCitation>();
        var flagged = false;
        foreach (var citation in claim.Citations)
        {
            if (!_sources.TryGetValue(citation.SourceId, out var source))
            {
                excluded.Add(new(citation.SourceId, "(missing source)", "The cited source is not in the database."));
                continue;
            }

            flagged |= source.Verification.IsFlaggedResearch();
            var decision = Trust(source);
            if (decision.IsTrusted) trusted.Add(ToView(source, citation.Locator));
            else excluded.Add(new(source.Id, source.Title, decision.Reason));
        }

        // A claim built partly on retracted or flagged research is withheld entirely, even if other sources are
        // fine: the reviewer may have taken the numbers or the conclusion from the flagged paper. It comes back
        // only after a developer re-reviews the claim and removes that citation.
        if (flagged)
            return new(claimId, false, claim, [], excluded,
                "A paper behind this advice has been retracted or flagged by its journal, so the advice is withheld.");

        if (trusted.Count == 0)
            return new(claimId, false, claim, trusted, excluded,
                "None of the sources behind this advice are trusted, so no answer is given.");

        return new(claimId, true, claim, trusted, excluded, null);
    }

    private static EvidenceCheck Unsupported(string claimId, Claim? claim, string reason) =>
        new(claimId, false, claim, Array.Empty<CitationView>(), Array.Empty<ExcludedCitation>(), reason);

    public static CitationView ToView(Source s, string locator) => new(
        s.Id, s.Title, s.Authors, s.Journal, s.Year, s.Url, s.Pmid, s.Doi, s.EvidenceType.ToString(), locator);
}
