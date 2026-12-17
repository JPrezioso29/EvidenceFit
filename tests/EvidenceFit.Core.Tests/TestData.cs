using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Core.Tests;

/// <summary>Builds evidence contexts from the real seed data, so tests exercise the evidence users actually get.</summary>
internal static class TestData
{
    public static List<SourceRule> SeedWhitelist() => SeedSources.All.Select(s => new SourceRule
    {
        Scope = RuleScope.Global, Target = RuleTarget.Source, Value = s.Id, Action = RuleAction.Whitelist, Reason = "seed",
    }).ToList();

    /// <summary>Seed sources and claims, seed whitelist, plus optional extra user rules.</summary>
    public static EvidenceContext Context(params SourceRule[] userRules) =>
        new(SeedSources.All, SeedClaims.All, SeedWhitelist(), userRules);

    public static SourceRule UserBlacklist(string sourceId) => new()
    {
        Scope = RuleScope.User, UserId = "u1", Target = RuleTarget.Source, Value = sourceId, Action = RuleAction.Blacklist, Reason = "test",
    };

    public static UserProfile Profile(int days = 4, Experience experience = Experience.Intermediate) => new()
    {
        Id = "u1",
        DisplayName = "Test",
        Sex = Sex.Male,
        BirthYear = DateTime.UtcNow.Year - 30,
        HeightCm = 180,
        BodyweightKg = 80,
        Experience = experience,
        DaysPerWeek = days,
    };

    public static IReadOnlyList<Exercise> Catalog => SeedExercises.All;
}
