using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.Extensions.Logging;

namespace EvidenceFit.Infrastructure.PubMed;

public sealed record ImportResult(IReadOnlyList<Source> Imported, IReadOnlyList<string> AlreadyPresent, IReadOnlyList<string> NotFound);

/// <param name="Flagged">Sources PubMed marks as retracted or under an expression of concern.</param>
/// <param name="NewlyFlagged">Titles of sources that were NOT flagged before this run. Worth a developer's attention.</param>
/// <param name="Skipped">Sources not checked because the developer blacklisted them and no claim cites them.</param>
public sealed record VerificationReport(int Checked, int Verified, int Mismatch, int NotFound, int Flagged,
    IReadOnlyList<string> NewlyFlagged, IReadOnlyList<string> Errors, int Skipped = 0);

/// <summary>
/// The evidence pipeline's ingestion step:
/// <list type="number">
///   <item><b>Import</b> papers from PubMed (by PMID or by search). They arrive verified (the data came from PubMed)
///         but NOT whitelisted, so they cannot back any advice yet.</item>
///   <item>A developer reads the paper, writes or updates a <see cref="Claim"/> citing it, and whitelists the source.
///         That human step is deliberate: automatically extracting advice from papers without review would risk wrong answers.</item>
///   <item><b>Verify</b> periodically (at startup and then every Evidence:ReverifyEveryHours) re-checks every PubMed
///         source against PubMed. A retraction or expression of concern, a title mismatch (for example a typo in a
///         hand-entered PMID) or a removed record makes the source untrusted automatically, and a retraction or
///         concern also withholds every claim that cites it (see <c>EvidenceContext.Check</c>).</item>
/// </list>
/// </summary>
public sealed class SourceIngestionService(PubMedClient pubmed, IEvidenceStore store, ILogger<SourceIngestionService> log)
{
    /// <summary>Publication types treated as high-level evidence when "reviewsOnly" is set on a search.</summary>
    public const string ReviewFilter = "(meta-analysis[pt] OR systematic review[pt] OR practice guideline[pt] OR guideline[pt])";

    public async Task<ImportResult> ImportPmidsAsync(IEnumerable<string> pmids, string addedBy, CancellationToken ct = default)
    {
        var requested = pmids.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct().ToList();
        var summaries = await pubmed.SummariesAsync(requested, ct);
        var imported = new List<Source>();
        var present = new List<string>();

        foreach (var pmid in requested)
        {
            if (!summaries.TryGetValue(pmid, out var s)) continue;
            if (await store.GetSourceByPmidAsync(pmid, ct) is not null) { present.Add(pmid); continue; }

            var source = new Source
            {
                Kind = SourceKind.PubMed,
                Pmid = pmid,
                Doi = s.Doi,
                Url = Source.PubMedUrl(pmid),
                Title = s.Title,
                Authors = s.Authors,
                Journal = s.Journal,
                Year = s.Year,
                EvidenceType = PubMedClient.MapEvidenceType(s.PublicationTypes),
                // A retracted or flagged paper can still be imported (so its status is visible), but never trusted.
                Verification = s.Integrity?.Status ?? VerificationStatus.Verified,
                VerifiedAtUtc = DateTime.UtcNow,
                VerificationNote = s.Integrity?.Note ?? "Imported from PubMed esummary.",
                AddedBy = addedBy,
            };
            await store.InsertSourceAsync(source, ct);
            imported.Add(source);
        }

        var notFound = requested.Where(p => !summaries.ContainsKey(p)).ToList();
        log.LogInformation("PubMed import: {Imported} imported, {Present} already present, {NotFound} not found", imported.Count, present.Count, notFound.Count);
        return new(imported, present, notFound);
    }

    public async Task<ImportResult> SearchAndImportAsync(string term, int maxResults, bool reviewsOnly, string addedBy, CancellationToken ct = default)
    {
        var query = reviewsOnly ? $"({term}) AND {ReviewFilter}" : term;
        var pmids = await pubmed.SearchAsync(query, maxResults, ct);
        return await ImportPmidsAsync(pmids, addedBy, ct);
    }

    /// <summary>
    /// Re-verifies every PubMed source, except those the developer blacklisted that no claim cites (ADR-018):
    /// they can never be trusted, so checking them only costs PubMed requests. A blacklisted source that a claim
    /// still cites IS checked, because its retraction must withhold that claim. User blacklists skip nothing,
    /// since the source still serves every other user. On a network error the existing status is kept (an outage
    /// must not silently mark good sources as bad, nor bad ones as good); the error is reported instead.
    /// </summary>
    public async Task<VerificationReport> VerifyAllAsync(CancellationToken ct = default)
    {
        var all = (await store.ListSourcesAsync(ct)).Where(s => s.Kind == SourceKind.PubMed && s.Pmid is not null).ToList();
        var sources = SourcesToVerify(all, await store.GlobalRulesAsync(ct), await store.ListClaimsAsync(ct));
        var report = await VerifyAsync(sources, ct);
        return report with { Skipped = all.Count - sources.Count };
    }

    /// <summary>The PubMed sources worth checking: all except developer-blacklisted ones that no live claim cites.</summary>
    public static List<Source> SourcesToVerify(IEnumerable<Source> sources, IEnumerable<SourceRule> globalRules, IEnumerable<Claim> claims)
    {
        var blacklist = globalRules.Where(r => r.Scope == RuleScope.Global && r.Action == RuleAction.Blacklist).ToList();
        var cited = claims.Where(c => c.Status != ClaimStatus.Retired).SelectMany(c => c.Citations).Select(c => c.SourceId).ToHashSet();
        return sources.Where(s => cited.Contains(s.Id) || !blacklist.Any(r => r.Matches(s))).ToList();
    }

    /// <summary>
    /// Re-verifies the PubMed sources a just-deleted developer blacklist rule was blocking, so a source that was
    /// skipped while blacklisted is not trusted on a stale status.
    /// </summary>
    public async Task<VerificationReport> VerifyMatchingAsync(SourceRule removedRule, CancellationToken ct = default)
    {
        var sources = (await store.ListSourcesAsync(ct)).Where(s => s.Kind == SourceKind.PubMed && s.Pmid is not null && removedRule.Matches(s)).ToList();
        return sources.Count == 0 ? new(0, 0, 0, 0, 0, [], []) : await VerifyAsync(sources, ct);
    }

    private async Task<VerificationReport> VerifyAsync(List<Source> sources, CancellationToken ct)
    {
        IReadOnlyDictionary<string, PubMedSummary> summaries;
        try
        {
            summaries = await pubmed.SummariesAsync(sources.Select(s => s.Pmid!), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            log.LogWarning(ex, "PubMed verification skipped: PubMed could not be reached");
            return new(0, 0, 0, 0, 0, [], [$"PubMed could not be reached: {ex.Message}. Existing verification status was kept."]);
        }

        int ok = 0, mismatch = 0, missing = 0, flagged = 0;
        var newlyFlagged = new List<string>();
        foreach (var s in sources)
        {
            var wasFlagged = s.Verification.IsFlaggedResearch();
            if (!summaries.TryGetValue(s.Pmid!, out var summary))
            {
                s.Verification = VerificationStatus.NotFound;
                s.VerificationNote = "PubMed returned no record for this PMID.";
                missing++;
            }
            else if (summary.Integrity is { } flag)
            {
                // Checked before the title: a retraction matters more than a typo, and retracted titles often
                // gain a "RETRACTED:" prefix that would otherwise look like a mismatch.
                s.Verification = flag.Status;
                s.VerificationNote = flag.Note;
                flagged++;
                if (!wasFlagged)
                {
                    newlyFlagged.Add(s.Title);
                    log.LogWarning("Source {SourceId} (PMID {Pmid}) is now {Status}: {Note} Claims citing it are withheld.",
                        s.Id, s.Pmid, flag.Status, flag.Note);
                }
            }
            else if (PubMedClient.NormalizeTitle(summary.Title) != PubMedClient.NormalizeTitle(s.Title))
            {
                s.Verification = VerificationStatus.Mismatch;
                s.VerificationNote = $"Stored title does not match PubMed: \"{summary.Title}\".";
                mismatch++;
            }
            else
            {
                s.Verification = VerificationStatus.Verified;
                s.VerificationNote = "Title matches PubMed.";
                ok++;
            }
            s.VerifiedAtUtc = DateTime.UtcNow;
            await store.ReplaceSourceAsync(s, ct);
        }

        log.LogInformation("PubMed verification: {Ok} verified, {Flagged} retracted or flagged, {Mismatch} mismatched, {Missing} not found",
            ok, flagged, mismatch, missing);
        return new(sources.Count, ok, mismatch, missing, flagged, newlyFlagged, []);
    }

    /// <summary>
    /// For each approved claim with a <see cref="Claim.ReviewSearchTerm"/>, asks PubMed for systematic reviews,
    /// meta-analyses and guidelines published since the claim was last reviewed, leaving out papers the claim
    /// already cites. Results are only listed for the developer (on the claim); they never change advice by
    /// themselves, because a newer review can agree with, refine or contradict the claim and a person must read it.
    /// A PubMed failure for one claim keeps that claim's previous list.
    /// </summary>
    public async Task<int> FindNewerEvidenceAsync(CancellationToken ct = default)
    {
        var withNews = 0;
        var sources = (await store.ListSourcesAsync(ct)).ToDictionary(s => s.Id);
        foreach (var claim in await store.ListClaimsAsync(ct))
        {
            if (claim.Status != ClaimStatus.Approved || string.IsNullOrWhiteSpace(claim.ReviewSearchTerm) || claim.ReviewedAtUtc is not { } reviewed)
                continue;
            try
            {
                var cited = claim.Citations.Select(c => sources.GetValueOrDefault(c.SourceId)?.Pmid).Where(p => p is not null).ToHashSet();
                // [edat] is the day the paper was added to PubMed. Publication dates ([dp]) are often only a month or
                // a year, which would list papers the reviewer could already have read. 3000 means "until now".
                var term = $"({claim.ReviewSearchTerm}) AND {ReviewFilter} AND (\"{reviewed.AddDays(1):yyyy/MM/dd}\"[edat] : \"3000\"[edat])";
                var pmids = (await pubmed.SearchAsync(term, 10, ct)).Where(p => !cited.Contains(p)).Take(5).ToList();
                var summaries = pmids.Count == 0 ? new Dictionary<string, PubMedSummary>() : await pubmed.SummariesAsync(pmids, ct);
                var found = pmids.Where(summaries.ContainsKey)
                    .Select(p => new NewerEvidence { Pmid = p, Title = summaries[p].Title, Year = summaries[p].Year })
                    .ToList();
                // Keep the first-seen date for papers already listed.
                foreach (var f in found)
                    if (claim.NewerEvidence.FirstOrDefault(n => n.Pmid == f.Pmid) is { } old) f.FoundAtUtc = old.FoundAtUtc;
                await store.SetNewerEvidenceAsync(claim.Id, found, ct);
                if (found.Count > 0) withNews++;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                log.LogWarning(ex, "Newer-evidence search failed for claim {ClaimId}; previous list kept.", claim.Id);
            }
        }
        return withNews;
    }
}
