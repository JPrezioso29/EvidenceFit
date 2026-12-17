using System.Text.Json;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Infrastructure.Stores.Local;

/// <summary>
/// The evidence the installed app ships with (evidence.json): sources, claims, the developer's global rules and
/// the exercise catalog. The developer exports it from the server's MongoDB (<see cref="ExportAsync"/>, run as
/// <c>EvidenceFit.Api --export-evidence path</c>) before building a release, so new topics reach users with the
/// next app version (ADR-020). Personal data is never part of it.
/// </summary>
public sealed class EvidenceBundle
{
    public const int CurrentFormat = 1;
    public int FormatVersion { get; set; } = CurrentFormat;
    public DateTime ExportedAtUtc { get; set; }
    public List<Source> Sources { get; set; } = [];
    public List<Claim> Claims { get; set; } = [];
    public List<SourceRule> GlobalRules { get; set; } = [];
    public List<Exercise> Exercises { get; set; } = [];

    public static async Task ExportAsync(IEvidenceStore evidence, IExerciseStore exercises, string path, CancellationToken ct = default)
    {
        var bundle = new EvidenceBundle
        {
            ExportedAtUtc = DateTime.UtcNow,
            Sources = await evidence.ListSourcesAsync(ct),
            // Retired claims are history, not advice; they stay on the server.
            Claims = (await evidence.ListClaimsAsync(ct)).Where(c => c.Status != ClaimStatus.Retired).ToList(),
            GlobalRules = await evidence.GlobalRulesAsync(ct),
            Exercises = await exercises.AllAsync(ct),
        };
        await File.WriteAllBytesAsync(path, JsonSerializer.SerializeToUtf8Bytes(bundle, LocalJson.Options), ct);
    }

    public static EvidenceBundle Read(string path)
    {
        var bundle = JsonSerializer.Deserialize<EvidenceBundle>(File.ReadAllBytes(path), LocalJson.Options)
                     ?? throw new InvalidOperationException($"The evidence file {path} is empty.");
        if (bundle.FormatVersion > CurrentFormat)
            throw new InvalidOperationException("The evidence file is newer than this app can read.");
        return bundle;
    }

    /// <summary>
    /// The seed evidence compiled into the app, used when no evidence.json is present (tests and development).
    /// The rules match what <see cref="DatabaseSeeder"/> creates on a new server database.
    /// </summary>
    public static EvidenceBundle FromSeed() => new()
    {
        ExportedAtUtc = SeedSources.VerifiedOn,
        Sources = LocalJson.Clone(SeedSources.All.ToList()),
        Claims = LocalJson.Clone(SeedClaims.All.ToList()),
        Exercises = LocalJson.Clone(SeedExercises.All.ToList()),
        GlobalRules =
        [
            .. SeedSources.All.Select(s => new SourceRule
            {
                Scope = RuleScope.Global, Target = RuleTarget.Source, Value = s.Id, Action = RuleAction.Whitelist,
                Reason = "Peer-reviewed seed source.", CreatedBy = "seed", CreatedAtUtc = SeedSources.VerifiedOn,
            }),
            .. DatabaseSeeder.TrustedReviewTypes.Select(t => new SourceRule
            {
                Scope = RuleScope.Global, Target = RuleTarget.EvidenceType, Value = t.ToString(), Action = RuleAction.Whitelist,
                Reason = "PubMed-verified reviews of this type are trusted without one-by-one approval (ADR-018).",
                CreatedBy = "seed", CreatedAtUtc = SeedSources.VerifiedOn,
            }),
        ],
    };
}
