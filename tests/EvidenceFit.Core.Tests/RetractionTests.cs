using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.PubMed;

namespace EvidenceFit.Core.Tests;

/// <summary>
/// Retracted or flagged research must never reach users: the source is untrusted whatever the rules say, and
/// any claim citing it is withheld even when its other sources are fine.
/// </summary>
public class RetractionTests
{
    private static Source Src(string id, VerificationStatus status) =>
        new() { Id = id, Title = id, Url = $"https://pubmed.ncbi.nlm.nih.gov/{id}/", Verification = status, EvidenceType = EvidenceType.MetaAnalysis };

    private static SourceRule Whitelist(string sourceId, RuleScope scope = RuleScope.Global) =>
        new() { Scope = scope, Target = RuleTarget.Source, Value = sourceId, Action = RuleAction.Whitelist, Reason = "reviewed" };

    private static Claim ClaimCiting(params string[] sourceIds) => new()
    {
        Id = "c1",
        Status = ClaimStatus.Approved,
        Statement = "s",
        Citations = sourceIds.Select(s => new ClaimCitation { SourceId = s, Locator = "Results" }).ToList(),
    };

    [Theory]
    [InlineData(VerificationStatus.Retracted, "retracted")]
    [InlineData(VerificationStatus.ExpressionOfConcern, "expression of concern")]
    public void Flagged_source_is_untrusted_even_when_whitelisted_by_everyone(VerificationStatus status, string reasonText)
    {
        var d = TrustEvaluator.Evaluate(Src("a", status), [Whitelist("a")], [Whitelist("a", RuleScope.User)]);
        Assert.False(d.IsTrusted);
        Assert.Contains(reasonText, d.Reason);
    }

    [Fact]
    public void Claim_citing_a_retracted_paper_is_withheld_even_if_other_sources_are_trusted()
    {
        var ctx = new EvidenceContext(
            [Src("good", VerificationStatus.Verified), Src("bad", VerificationStatus.Retracted)],
            [ClaimCiting("good", "bad")], [Whitelist("good"), Whitelist("bad")], []);

        var check = ctx.Check("c1");

        Assert.False(check.IsSupported);
        Assert.Empty(check.TrustedCitations);
        Assert.Contains("retracted", check.Reason);
        Assert.Contains(check.ExcludedCitations, e => e.SourceId == "bad");
    }

    [Fact]
    public void Claim_with_a_mismatched_source_still_stands_on_its_other_trusted_sources()
    {
        // A title mismatch is a bookkeeping problem, not doubt about the research: only that citation is dropped.
        var ctx = new EvidenceContext(
            [Src("good", VerificationStatus.Verified), Src("typo", VerificationStatus.Mismatch)],
            [ClaimCiting("good", "typo")], [Whitelist("good"), Whitelist("typo")], []);

        var check = ctx.Check("c1");

        Assert.True(check.IsSupported);
        Assert.Single(check.TrustedCitations);
    }

    [Fact]
    public void PubMed_retracted_publication_type_is_a_retraction()
    {
        var flag = PubMedClient.ClassifyIntegrity(["Journal Article", "Retracted Publication"], []);
        Assert.Equal(VerificationStatus.Retracted, flag?.Status);
    }

    [Fact]
    public void PubMed_retraction_link_is_a_retraction_and_names_the_notice()
    {
        var flag = PubMedClient.ClassifyIntegrity(["Journal Article"], [new("Comment in", "1"), new("Retraction in", "20137807")]);
        Assert.Equal(VerificationStatus.Retracted, flag?.Status);
        Assert.Contains("20137807", flag!.Note);
    }

    [Fact]
    public void A_retraction_notice_record_is_not_a_study()
    {
        Assert.Equal(VerificationStatus.Retracted, PubMedClient.ClassifyIntegrity(["Retraction Notice"], [])?.Status);
    }

    [Fact]
    public void Expression_of_concern_is_flagged_but_retraction_wins_when_both_exist()
    {
        Assert.Equal(VerificationStatus.ExpressionOfConcern,
            PubMedClient.ClassifyIntegrity(["Journal Article"], [new("Expression of concern in", "5")])?.Status);
        Assert.Equal(VerificationStatus.Retracted,
            PubMedClient.ClassifyIntegrity(["Journal Article"], [new("Expression of concern in", "5"), new("Retraction in", "6")])?.Status);
    }

    [Fact]
    public void Ordinary_paper_with_comments_and_errata_is_not_flagged()
    {
        Assert.Null(PubMedClient.ClassifyIntegrity(["Journal Article", "Meta-Analysis"], [new("Comment in", "1"), new("Erratum in", "2")]));
    }
}
