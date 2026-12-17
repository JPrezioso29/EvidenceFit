using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Core.Tests;

/// <summary>The re-review schedule (ADR-016): due after 12 months, withheld from users 6 months after that.</summary>
public class ClaimReviewTests
{
    private static readonly DateTime Reviewed = new(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ReviewPolicy Policy = new() { ReviewEveryMonths = 12, GraceMonths = 6 };

    private static Claim Approved() => new()
    {
        Id = "test.claim", Statement = "A test claim.", Status = ClaimStatus.Approved, ReviewedBy = "dev", ReviewedAtUtc = Reviewed,
        Citations = [new ClaimCitation { SourceId = "s1", Locator = "Abstract" }],
    };

    private static EvidenceContext Context(Claim claim, DateTime now) => new(
        [new Source { Id = "s1", Title = "S1", Pmid = "1", Kind = SourceKind.PubMed, EvidenceType = EvidenceType.SystematicReview, Verification = VerificationStatus.Verified }],
        [claim],
        [new SourceRule { Scope = RuleScope.Global, Target = RuleTarget.Source, Value = "s1", Action = RuleAction.Whitelist }],
        [], Policy, now);

    [Theory]
    [InlineData(2026, 6, 1, ReviewState.Current)]
    [InlineData(2027, 1, 15, ReviewState.Due)]
    [InlineData(2027, 7, 14, ReviewState.Due)]
    [InlineData(2027, 7, 15, ReviewState.Overdue)]
    public void State_follows_the_schedule(int y, int m, int d, ReviewState expected)
    {
        var status = ClaimReview.Status(Approved(), Policy, new DateTime(y, m, d, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(expected, status.State);
        Assert.Equal(Reviewed.AddMonths(12), status.DueUtc);
        Assert.Equal(Reviewed.AddMonths(18), status.WithheldFromUtc);
    }

    [Fact]
    public void Drafts_have_no_schedule()
    {
        var claim = Approved();
        claim.Status = ClaimStatus.Draft;
        Assert.Equal(ReviewState.NotApplicable, ClaimReview.Status(claim, Policy, Reviewed).State);
    }

    [Fact]
    public void A_due_claim_is_still_used()
    {
        Assert.True(Context(Approved(), Reviewed.AddMonths(13)).Check("test.claim").IsSupported);
    }

    [Fact]
    public void An_overdue_claim_is_withheld_with_a_reason()
    {
        var check = Context(Approved(), Reviewed.AddMonths(19)).Check("test.claim");
        Assert.False(check.IsSupported);
        Assert.Contains("re-review", check.Reason);
    }

    [Fact]
    public void Without_a_policy_claims_never_expire()
    {
        var ctx = new EvidenceContext(
            [new Source { Id = "s1", Title = "S1", Pmid = "1", Kind = SourceKind.PubMed, EvidenceType = EvidenceType.SystematicReview, Verification = VerificationStatus.Verified }],
            [Approved()],
            [new SourceRule { Scope = RuleScope.Global, Target = RuleTarget.Source, Value = "s1", Action = RuleAction.Whitelist }],
            [], nowUtc: Reviewed.AddYears(10));
        Assert.True(ctx.Check("test.claim").IsSupported);
    }

    [Fact]
    public void Every_seed_claim_has_a_search_term_for_newer_reviews()
    {
        Assert.All(SeedClaims.All, c => Assert.False(string.IsNullOrWhiteSpace(c.ReviewSearchTerm), c.Id));
    }
}
