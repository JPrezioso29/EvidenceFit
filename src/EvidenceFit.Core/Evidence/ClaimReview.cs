namespace EvidenceFit.Core.Evidence;

/// <summary>
/// Optional calendar for re-reviews (configuration section Evidence:Review). Off by default (0): reviews are
/// triggered by events instead, namely a retracted source (automatic) or newer research found by the daily check
/// (ADR-018). When set, a claim is <see cref="ReviewState.Due"/> <see cref="ReviewEveryMonths"/> after its last
/// review, and <see cref="ReviewState.Overdue"/> <see cref="GraceMonths"/> after that, at which point users get no
/// answer from it. Only turn it on if someone has the time to re-review every claim on that schedule.
/// </summary>
public sealed class ReviewPolicy
{
    public int ReviewEveryMonths { get; set; }
    public int GraceMonths { get; set; } = 6;
}

public enum ReviewState
{
    /// <summary>Reviewed recently enough.</summary>
    Current,
    /// <summary>Past its review date: still used, shown to the developer as needing re-review.</summary>
    Due,
    /// <summary>Past the grace period too: withheld from users until re-reviewed.</summary>
    Overdue,
    /// <summary>Not approved, or never reviewed: nothing to schedule.</summary>
    NotApplicable,
}

/// <param name="DueUtc">Null when no calendar is configured.</param>
public sealed record ReviewStatus(ReviewState State, DateTime? DueUtc, DateTime? WithheldFromUtc);

public static class ClaimReview
{
    public static ReviewStatus Status(Claim claim, ReviewPolicy policy, DateTime nowUtc)
    {
        if (claim.Status != ClaimStatus.Approved || claim.ReviewedAtUtc is not { } reviewed)
            return new(ReviewState.NotApplicable, null, null);
        if (policy.ReviewEveryMonths <= 0)
            return new(ReviewState.Current, null, null);
        var due = reviewed.AddMonths(policy.ReviewEveryMonths);
        var withheld = due.AddMonths(policy.GraceMonths);
        var state = nowUtc >= withheld ? ReviewState.Overdue : nowUtc >= due ? ReviewState.Due : ReviewState.Current;
        return new(state, due, withheld);
    }
}

/// <summary>
/// One saved version of a claim (MongoDB collection <c>claimRevisions</c>). Written every time a claim is
/// created, edited or re-reviewed and never changed afterwards, so the full approval record is kept:
/// what the claim said, who approved it and when.
/// </summary>
public sealed class ClaimRevision
{
    public string Id { get; set; } = Ids.New();
    public string ClaimId { get; set; } = "";
    public int Version { get; set; }
    public string Change { get; set; } = "";
    public string ChangedBy { get; set; } = "";
    public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Optional reviewer's note, for example what was checked during a re-review.</summary>
    public string? Note { get; set; }
    /// <summary>The claim exactly as it was saved.</summary>
    public Claim Snapshot { get; set; } = new();
}

/// <summary>A review or guideline PubMed lists for the claim's topic, published after the claim's last review.</summary>
public sealed class NewerEvidence
{
    public string Pmid { get; set; } = "";
    public string Title { get; set; } = "";
    public int? Year { get; set; }
    public DateTime FoundAtUtc { get; set; } = DateTime.UtcNow;
}

public static class ClaimChange
{
    public const string Seeded = "Seeded";
    public const string Recorded = "Recorded (claim existed before revision history)";
    public const string Created = "Created";
    public const string Edited = "Edited";
    public const string ReReviewed = "Re-reviewed";
}
