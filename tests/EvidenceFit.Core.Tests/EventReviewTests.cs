using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.PubMed;

namespace EvidenceFit.Core.Tests;

/// <summary>ADR-018: reviews triggered by events, not a calendar; blacklisted sources not checked needlessly.</summary>
public class EventReviewTests
{
    private static Source Paper(string id, string journal = "J Test") => new()
    {
        Id = id, Title = id, Pmid = id, Journal = journal, Kind = SourceKind.PubMed,
        EvidenceType = EvidenceType.MetaAnalysis, Verification = VerificationStatus.Verified,
    };

    private static SourceRule Rule(RuleAction action, RuleTarget target, string value, RuleScope scope = RuleScope.Global) =>
        new() { Scope = scope, Action = action, Target = target, Value = value, UserId = scope == RuleScope.User ? "u1" : null };

    private static Claim Citing(string sourceId, ClaimStatus status = ClaimStatus.Approved) => new()
    {
        Id = "test.claim", Statement = "A test claim.", Status = status, ReviewedAtUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        Citations = [new ClaimCitation { SourceId = sourceId, Locator = "Abstract" }],
    };

    [Fact]
    public void With_no_calendar_old_reviews_never_expire()
    {
        var status = ClaimReview.Status(Citing("a"), new ReviewPolicy(), new DateTime(2040, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(ReviewState.Current, status.State);
        Assert.Null(status.DueUtc);
    }

    [Fact]
    public void The_default_policy_has_no_calendar()
    {
        Assert.Equal(0, new ReviewPolicy().ReviewEveryMonths);
    }

    [Fact]
    public void Advice_whose_claim_has_unreviewed_newer_research_says_so_and_is_still_given()
    {
        var claim = Citing("a");
        claim.NewerEvidence = [new NewerEvidence { Pmid = "999", Title = "A newer review" }];
        var ctx = new EvidenceContext([Paper("a")], [claim], [Rule(RuleAction.Whitelist, RuleTarget.Source, "a")], [], new ReviewPolicy());

        var rec = Recommendation<string>.FromChecks([ctx.Check("test.claim")], () => ("value", "summary"));

        Assert.True(rec.HasAnswer);
        Assert.Contains(Recommendation<string>.NewerResearchCaveat, rec.Caveats);
        // The papers themselves are listed for the user (ADR-019), and the note promises no review.
        Assert.Equal("999", Assert.Single(rec.NewerResearch).Pmid);
        Assert.DoesNotContain("review.", Recommendation<string>.NewerResearchCaveat.Replace("Newer reviews", ""));
    }

    [Fact]
    public void Advice_without_newer_research_has_no_such_note()
    {
        var ctx = new EvidenceContext([Paper("a")], [Citing("a")], [Rule(RuleAction.Whitelist, RuleTarget.Source, "a")], []);
        var rec = Recommendation<string>.FromChecks([ctx.Check("test.claim")], () => ("value", "summary"));
        Assert.Empty(rec.Caveats);
    }

    [Fact]
    public void Developer_blacklisted_uncited_sources_are_not_checked()
    {
        var picked = SourceIngestionService.SourcesToVerify(
            [Paper("keep"), Paper("blocked"), Paper("blocked-journal", journal: "Bad Journal")],
            [Rule(RuleAction.Blacklist, RuleTarget.Source, "blocked"), Rule(RuleAction.Blacklist, RuleTarget.Journal, "bad journal")],
            []);
        Assert.Equal(["keep"], picked.Select(s => s.Id));
    }

    [Fact]
    public void A_blacklisted_source_a_claim_still_cites_is_checked_so_a_retraction_can_withhold_the_claim()
    {
        var picked = SourceIngestionService.SourcesToVerify([Paper("blocked")], [Rule(RuleAction.Blacklist, RuleTarget.Source, "blocked")], [Citing("blocked")]);
        Assert.Single(picked);
    }

    [Fact]
    public void Citations_from_retired_claims_do_not_keep_a_blacklisted_source_in_the_check()
    {
        var picked = SourceIngestionService.SourcesToVerify([Paper("blocked")], [Rule(RuleAction.Blacklist, RuleTarget.Source, "blocked")], [Citing("blocked", ClaimStatus.Retired)]);
        Assert.Empty(picked);
    }

    [Fact]
    public void A_user_blacklist_skips_nothing_because_other_users_still_rely_on_the_source()
    {
        var picked = SourceIngestionService.SourcesToVerify([Paper("a")], [Rule(RuleAction.Blacklist, RuleTarget.Source, "a", RuleScope.User)], []);
        Assert.Single(picked);
    }
}
