namespace EvidenceFit.Core.Evidence;

/// <summary>
/// Every piece of advice the API returns is a <see cref="Recommendation{T}"/>. It is either
/// <list type="bullet">
///   <item>an answer: a value, a plain-language summary, and at least one trusted citation; or</item>
///   <item>a "no answer": no value, plus the reason no answer could be given.</item>
/// </list>
/// The constructor is private. The only way to build an answer is <see cref="Answer"/>, which refuses
/// (throws) unless every evidence check it is based on is supported. That makes "never recommend without
/// citing a trusted source" a rule the compiler and runtime enforce, not a convention.
/// </summary>
public sealed record Recommendation<T>
{
    public bool HasAnswer { get; }
    public T? Value { get; }
    public string Summary { get; }
    public IReadOnlyList<CitationView> Citations { get; }
    public IReadOnlyList<ExcludedCitation> ExcludedCitations { get; }
    public string? NoAnswerReason { get; }
    public IReadOnlyList<string> ClaimIds { get; }

    /// <summary>Notes the user should see that are not themselves recommendations (for example "the source gives no figure for advanced lifters").</summary>
    public IReadOnlyList<string> Caveats { get; }

    /// <summary>
    /// Reviews and guidelines on this topic added to PubMed after the advice was written (found by the daily search).
    /// Nobody compares them with the advice (ADR-019), so they are listed for the user to read for themselves.
    /// </summary>
    public IReadOnlyList<NewerEvidence> NewerResearch { get; private init; } = [];

    private Recommendation(bool hasAnswer, T? value, string summary, IReadOnlyList<CitationView> citations,
        IReadOnlyList<ExcludedCitation> excluded, string? noAnswerReason, IReadOnlyList<string> claimIds, IReadOnlyList<string> caveats)
    {
        HasAnswer = hasAnswer;
        Value = value;
        Summary = summary;
        Citations = citations;
        ExcludedCitations = excluded;
        NoAnswerReason = noAnswerReason;
        ClaimIds = claimIds;
        Caveats = caveats;
    }

    public const string NewerResearchCaveat =
        "Newer reviews on this topic were published after this advice was written. They have not been compared with this advice; they are listed below so you can read them.";

    /// <summary>Builds an answer. Throws if any basis check is unsupported or no trusted citation exists.</summary>
    public static Recommendation<T> Answer(T value, string summary, IEnumerable<EvidenceCheck> basis, IEnumerable<string>? caveats = null)
    {
        var checks = basis.ToList();
        if (checks.Count == 0)
            throw new InvalidOperationException("A recommendation must be based on at least one evidence check.");
        var unsupported = checks.FirstOrDefault(c => !c.IsSupported);
        if (unsupported is not null)
            throw new InvalidOperationException($"Cannot recommend: claim '{unsupported.ClaimId}' is not supported. Use NoAnswer instead.");

        // Several claims often cite the same paper (the ACSM position stand backs four of them). Show each
        // source once, listing every place in it that is cited, in first-seen order.
        var citations = checks.SelectMany(c => c.TrustedCitations)
            .GroupBy(c => c.SourceId)
            .Select(g => g.First() with { Locator = string.Join("; ", g.Select(c => c.Locator).Distinct()) })
            .ToList();
        if (citations.Count == 0)
            throw new InvalidOperationException("A recommendation must cite at least one trusted source.");

        var excluded = checks.SelectMany(c => c.ExcludedCitations).DistinctBy(e => e.SourceId).ToList();

        // Advice stays in use when newer research appears, and users are told and shown the papers (ADR-019).
        // Done here, once, so every recommendation in the app gets it.
        var newer = checks.SelectMany(c => c.Claim?.NewerEvidence ?? []).DistinctBy(n => n.Pmid).ToList();
        var allCaveats = (caveats ?? []).ToList();
        if (newer.Count > 0) allCaveats.Add(NewerResearchCaveat);
        return new(true, value, summary, citations, excluded, null,
            checks.Select(c => c.ClaimId).Distinct().ToList(), allCaveats) { NewerResearch = newer };
    }

    /// <summary>Builds a "no answer" that explains why. Use whenever evidence is missing, untrusted or not applicable.</summary>
    public static Recommendation<T> NoAnswer(string reason, IEnumerable<EvidenceCheck>? basis = null)
    {
        var checks = (basis ?? []).ToList();
        var excluded = checks.SelectMany(c => c.ExcludedCitations).DistinctBy(e => e.SourceId).ToList();
        return new(false, default, "", Array.Empty<CitationView>(), excluded, reason,
            checks.Select(c => c.ClaimId).Distinct().ToList(), Array.Empty<string>());
    }

    /// <summary>
    /// The usual pattern: if all checks are supported, build the value; otherwise return a "no answer"
    /// naming the first unsupported check's reason.
    /// </summary>
    public static Recommendation<T> FromChecks(IEnumerable<EvidenceCheck> basis, Func<(T Value, string Summary)> build, IEnumerable<string>? caveats = null)
    {
        var checks = basis.ToList();
        var failed = checks.FirstOrDefault(c => !c.IsSupported);
        if (failed is not null) return NoAnswer(failed.Reason ?? "Evidence unavailable.", checks);
        var (value, summary) = build();
        return Answer(value, summary, checks, caveats);
    }
}
