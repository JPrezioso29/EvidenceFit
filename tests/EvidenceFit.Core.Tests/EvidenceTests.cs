using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Core.Tests;

public class TrustEvaluatorTests
{
    private static Source Verified(string id = "s1", string journal = "J Test", string url = "https://pubmed.ncbi.nlm.nih.gov/1/") =>
        new() { Id = id, Journal = journal, Url = url, Verification = VerificationStatus.Verified, EvidenceType = EvidenceType.MetaAnalysis };

    private static SourceRule Rule(RuleScope scope, RuleTarget target, string value, RuleAction action) =>
        new() { Scope = scope, Target = target, Value = value, Action = action, Reason = "r" };

    [Fact]
    public void Unverified_source_is_never_trusted_even_if_whitelisted()
    {
        var s = Verified();
        s.Verification = VerificationStatus.Mismatch;
        var d = TrustEvaluator.Evaluate(s, [Rule(RuleScope.Global, RuleTarget.Source, "s1", RuleAction.Whitelist)], []);
        Assert.False(d.IsTrusted);
    }

    [Fact]
    public void Verified_source_without_any_whitelist_is_not_trusted()
    {
        Assert.False(TrustEvaluator.Evaluate(Verified(), [], []).IsTrusted);
    }

    [Fact]
    public void Global_blacklist_beats_user_whitelist()
    {
        var d = TrustEvaluator.Evaluate(Verified(),
            [Rule(RuleScope.Global, RuleTarget.Journal, "j test", RuleAction.Blacklist)],
            [Rule(RuleScope.User, RuleTarget.Source, "s1", RuleAction.Whitelist)]);
        Assert.False(d.IsTrusted);
        Assert.Contains("developer", d.Reason);
    }

    [Fact]
    public void User_blacklist_beats_global_whitelist()
    {
        var d = TrustEvaluator.Evaluate(Verified(),
            [Rule(RuleScope.Global, RuleTarget.Source, "s1", RuleAction.Whitelist)],
            [Rule(RuleScope.User, RuleTarget.EvidenceType, "MetaAnalysis", RuleAction.Blacklist)]);
        Assert.False(d.IsTrusted);
        Assert.Contains("you", d.Reason);
    }

    [Fact]
    public void User_whitelist_can_trust_a_verified_source_the_developer_left_neutral()
    {
        Assert.True(TrustEvaluator.Evaluate(Verified(), [], [Rule(RuleScope.User, RuleTarget.Source, "s1", RuleAction.Whitelist)]).IsTrusted);
    }

    [Fact]
    public void Domain_rule_matches_subdomains_and_ignores_www()
    {
        var s = Verified(url: "https://www.guidelines.example.org/page");
        Assert.True(Rule(RuleScope.Global, RuleTarget.Domain, "example.org", RuleAction.Blacklist).Matches(s));
        Assert.False(Rule(RuleScope.Global, RuleTarget.Domain, "other.org", RuleAction.Blacklist).Matches(s));
    }
}

public class EvidenceContextTests
{
    [Fact]
    public void Unknown_claim_is_unsupported()
    {
        var check = TestData.Context().Check("does.not.exist");
        Assert.False(check.IsSupported);
        Assert.Empty(check.TrustedCitations);
    }

    [Fact]
    public void Draft_claim_is_unsupported()
    {
        var claims = SeedClaims.All.Select(c => c.Id == ClaimKeys.RecoverySleep
            ? new Claim { Id = c.Id, Statement = c.Statement, Parameters = c.Parameters, Citations = c.Citations, Status = ClaimStatus.Draft }
            : c);
        var ctx = new EvidenceContext(SeedSources.All, claims, TestData.SeedWhitelist(), []);
        Assert.False(ctx.Check(ClaimKeys.RecoverySleep).IsSupported);
    }

    [Fact]
    public void Blacklisting_the_only_source_removes_the_claim()
    {
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.WatsonSleep2015));
        var check = ctx.Check(ClaimKeys.RecoverySleep);
        Assert.False(check.IsSupported);
        Assert.Single(check.ExcludedCitations);
    }

    [Fact]
    public void Blacklisting_one_of_two_sources_keeps_the_claim_but_drops_that_citation()
    {
        var ctx = TestData.Context(TestData.UserBlacklist(SeedSources.IrakiOffseason2019));
        var check = ctx.Check(ClaimKeys.NutritionProteinBuild);
        Assert.True(check.IsSupported);
        Assert.All(check.TrustedCitations, c => Assert.NotEqual(SeedSources.IrakiOffseason2019, c.SourceId));
        Assert.Contains(check.ExcludedCitations, e => e.SourceId == SeedSources.IrakiOffseason2019);
    }
}

public class RecommendationTests
{
    [Fact]
    public void Answer_refuses_an_unsupported_basis()
    {
        var unsupported = TestData.Context().Check("does.not.exist");
        Assert.Throws<InvalidOperationException>(() => Recommendation<int>.Answer(1, "x", [unsupported]));
    }

    [Fact]
    public void Answer_requires_at_least_one_check()
    {
        Assert.Throws<InvalidOperationException>(() => Recommendation<int>.Answer(1, "x", []));
    }

    [Fact]
    public void FromChecks_returns_no_answer_with_the_reason_instead_of_throwing()
    {
        var unsupported = TestData.Context().Check("does.not.exist");
        var rec = Recommendation<int>.FromChecks([unsupported], () => (1, "x"));
        Assert.False(rec.HasAnswer);
        Assert.Empty(rec.Citations);
        Assert.False(string.IsNullOrEmpty(rec.NoAnswerReason));
    }

    [Fact]
    public void Answers_always_carry_citations()
    {
        var rec = Recommendation<int>.FromChecks([TestData.Context().Check(ClaimKeys.RecoverySleep)], () => (7, "x"));
        Assert.True(rec.HasAnswer);
        Assert.NotEmpty(rec.Citations);
    }

    [Fact]
    public void A_source_cited_by_several_claims_is_listed_once_with_every_locator()
    {
        // Both claims cite the ACSM 2009 position stand, at different places in it.
        var ctx = TestData.Context();
        var rec = Recommendation<int>.FromChecks([ctx.Check(ClaimKeys.TrainingRepRange), ctx.Check(ClaimKeys.TrainingVolume)], () => (1, "x"));

        Assert.Equal(rec.Citations.Count, rec.Citations.Select(c => c.SourceId).Distinct().Count());
        var acsm = Assert.Single(rec.Citations, c => c.SourceId == "pmid-19204579");
        Assert.Contains(";", acsm.Locator);
    }
}
