using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Nutrition;
using EvidenceFit.Infrastructure.Stores;

namespace EvidenceFit.App.Services;

public sealed record GuidanceView(
    IReadOnlyList<GuidanceSection> Sections,
    Recommendation<WeightTrend> Trend,
    IReadOnlyList<BodyweightEntry> RecentWeights);

/// <summary>Nutrition, recovery, supplements and the bodyweight trend check.</summary>
public sealed class GuidanceService(IProfileStore profiles, IBodyweightStore bodyweight, IEvidenceStore evidence)
{
    public async Task<GuidanceView> GetAsync(string userId, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        var ctx = await evidence.LoadContextAsync(userId, ct);
        var weights = await bodyweight.RecentAsync(userId, 28, ct);
        return new(NutritionAdvisor.Build(profile, ctx, DateTime.UtcNow), NutritionAdvisor.Trend(profile, weights, ctx), weights);
    }

    public async Task LogWeightAsync(string userId, DateTime dateUtc, double weightKg, CancellationToken ct)
    {
        _ = await profiles.GetAsync(userId, ct) ?? throw new KeyNotFoundException("Profile not found.");
        await bodyweight.UpsertAsync(new BodyweightEntry { UserId = userId, DateUtc = dateUtc, WeightKg = weightKg }, ct);
    }
}
