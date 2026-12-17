namespace EvidenceFit.Core.Evidence;

/// <summary>Where a source came from. PubMed sources can be re-verified automatically; web sources are verified by a developer.</summary>
public enum SourceKind { PubMed, Web }

/// <summary>Study design. Lets users and developers trust or distrust whole categories (for example "no narrative reviews").</summary>
public enum EvidenceType
{
    MetaAnalysis,
    SystematicReview,
    PositionStand,
    ConsensusStatement,
    RandomizedControlledTrial,
    NarrativeReview,
    ValidationStudy,
    Other
}

/// <summary>
/// Whether the stored bibliographic data was confirmed against the publisher of record.
/// Only <see cref="Verified"/> sources can ever back a recommendation (see <see cref="TrustEvaluator"/>).
/// </summary>
/// <summary>
/// What the last check against PubMed found. Only <see cref="Verified"/> sources can ever be trusted.
/// <see cref="Retracted"/> and <see cref="ExpressionOfConcern"/> come from PubMed's own retraction and
/// "expression of concern" links (see <c>PubMedClient</c>); they also withhold every claim that cites the source.
/// </summary>
public enum VerificationStatus
{
    Unverified,
    Verified,
    Mismatch,
    NotFound,
    /// <summary>The paper was retracted by its journal or authors (or the record is itself a retraction notice).</summary>
    Retracted,
    /// <summary>The journal has published an expression of concern: serious doubts, not yet a retraction.</summary>
    ExpressionOfConcern,
}

public static class VerificationStatusExtensions
{
    /// <summary>
    /// True for statuses that mean the research itself is in doubt, as opposed to a bookkeeping problem
    /// (unverified, wrong title, missing record). These withhold any claim that cites the source at all.
    /// </summary>
    public static bool IsFlaggedResearch(this VerificationStatus status) =>
        status is VerificationStatus.Retracted or VerificationStatus.ExpressionOfConcern;
}

/// <summary>
/// One citable publication (a paper, position stand or web page). A source by itself says nothing:
/// advice comes from <see cref="Claim"/>s, and each claim cites one or more sources.
/// Stored in the MongoDB collection <c>sources</c>.
/// </summary>
public sealed class Source
{
    public string Id { get; set; } = Ids.New();
    public SourceKind Kind { get; set; }
    public string? Pmid { get; set; }
    public string? Doi { get; set; }
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Authors { get; set; } = "";
    public string Journal { get; set; } = "";
    public int? Year { get; set; }
    public EvidenceType EvidenceType { get; set; } = EvidenceType.Other;

    public VerificationStatus Verification { get; set; } = VerificationStatus.Unverified;
    public DateTime? VerifiedAtUtc { get; set; }
    public string? VerificationNote { get; set; }

    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;
    public string AddedBy { get; set; } = "";

    /// <summary>Host name of <see cref="Url"/> without "www.", used by domain-level trust rules.</summary>
    public string GetDomain()
    {
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri)) return "";
        var host = uri.Host.ToLowerInvariant();
        return host.StartsWith("www.") ? host[4..] : host;
    }

    public static string PubMedUrl(string pmid) => $"https://pubmed.ncbi.nlm.nih.gov/{pmid}/";
}

/// <summary>Id generation in one place so every document uses the same format.</summary>
public static class Ids
{
    public static string New() => Guid.NewGuid().ToString("N");
}
