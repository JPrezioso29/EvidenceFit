using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EvidenceFit.Core.Evidence;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Infrastructure.PubMed;

/// <summary>Bound from the "PubMed" section of appsettings.json.</summary>
public sealed class PubMedOptions
{
    public string BaseUrl { get; set; } = "https://eutils.ncbi.nlm.nih.gov/entrez/eutils/";

    /// <summary>NCBI asks clients to identify themselves with a tool name.</summary>
    public string Tool { get; set; } = "EvidenceFit";

    /// <summary>Optional contact email NCBI can use if the tool misbehaves. Leave empty unless the deployer chooses to set one.</summary>
    public string Email { get; set; } = "";

    /// <summary>Optional free NCBI API key; raises the limit from 3 to 10 requests per second.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Minimum gap between requests. 350 ms keeps us under NCBI's 3 requests/second limit without a key.</summary>
    public int MinDelayMs { get; set; } = 350;
}

/// <param name="Links">PubMed's links to related records, for example ("Retraction in", "20137807").</param>
public sealed record PubMedSummary(string Pmid, string Title, string Journal, int? Year, string Authors, string? Doi,
    IReadOnlyList<string> PublicationTypes, IReadOnlyList<PubMedLink> Links)
{
    /// <summary>Retraction or expression-of-concern status according to PubMed, or null when there is none.</summary>
    public IntegrityFlag? Integrity => PubMedClient.ClassifyIntegrity(PublicationTypes, Links);
}

public sealed record PubMedLink(string Type, string? Pmid);

/// <summary>A problem with the research itself, found in PubMed's record, and a sentence explaining it.</summary>
public sealed record IntegrityFlag(VerificationStatus Status, string Note);

/// <summary>
/// Client for NCBI E-utilities (free, public, no account needed). This is the app's "scraper": rather than
/// parsing arbitrary web pages, which is fragile and can misread a page, it uses PubMed's structured API, so the
/// bibliographic data (title, journal, year, publication type) is exact.
/// Usage policy: https://www.ncbi.nlm.nih.gov/books/NBK25497/ (max 3 requests/second without an API key).
/// </summary>
public sealed class PubMedClient(HttpClient http, IOptions<PubMedOptions> options)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastCallUtc = DateTime.MinValue;
    private readonly PubMedOptions _o = options.Value;

    /// <summary>esearch: returns PMIDs matching a PubMed query (same syntax as the PubMed website).</summary>
    public async Task<IReadOnlyList<string>> SearchAsync(string term, int maxResults, CancellationToken ct = default)
    {
        var url = $"esearch.fcgi?db=pubmed&retmode=json&sort=relevance&retmax={Math.Clamp(maxResults, 1, 100)}&term={Uri.EscapeDataString(term)}";
        using var doc = await GetJsonAsync(url, ct);
        return doc.RootElement.GetProperty("esearchresult").GetProperty("idlist").EnumerateArray()
            .Select(e => e.GetString()!).ToList();
    }

    /// <summary>esummary: returns metadata per PMID. PMIDs PubMed does not know are absent from the result.</summary>
    public async Task<IReadOnlyDictionary<string, PubMedSummary>> SummariesAsync(IEnumerable<string> pmids, CancellationToken ct = default)
    {
        var ids = pmids.Where(p => Regex.IsMatch(p, @"^\d{1,9}$")).Distinct().ToList();
        var result = new Dictionary<string, PubMedSummary>();
        foreach (var batch in ids.Chunk(100))
        {
            using var doc = await GetJsonAsync($"esummary.fcgi?db=pubmed&retmode=json&id={string.Join(",", batch)}", ct);
            if (!doc.RootElement.TryGetProperty("result", out var root)) continue;
            foreach (var id in batch)
            {
                if (!root.TryGetProperty(id, out var r) || r.TryGetProperty("error", out _)) continue;
                result[id] = Parse(id, r);
            }
        }
        return result;
    }

    private static PubMedSummary Parse(string pmid, JsonElement r)
    {
        string Str(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        var authors = r.TryGetProperty("authors", out var a)
            ? a.EnumerateArray().Select(x => x.GetProperty("name").GetString() ?? "").Where(n => n.Length > 0).ToList()
            : [];
        var authorText = authors.Count switch
        {
            0 => "",
            <= 3 => string.Join(", ", authors),
            _ => string.Join(", ", authors.Take(3)) + ", et al."
        };

        string? doi = null;
        if (r.TryGetProperty("articleids", out var ids))
            doi = ids.EnumerateArray()
                .Where(x => x.GetProperty("idtype").GetString() == "doi")
                .Select(x => x.GetProperty("value").GetString())
                .FirstOrDefault();

        var pubTypes = r.TryGetProperty("pubtype", out var pt)
            ? pt.EnumerateArray().Select(x => x.GetString() ?? "").ToList()
            : [];

        // "references" holds PubMed's comment/correction links, e.g. {"reftype": "Retraction in", "pmid": 20137807}.
        var links = r.TryGetProperty("references", out var refs) && refs.ValueKind == JsonValueKind.Array
            ? refs.EnumerateArray()
                .Where(x => x.TryGetProperty("reftype", out _))
                .Select(x => new PubMedLink(
                    x.GetProperty("reftype").GetString() ?? "",
                    x.TryGetProperty("pmid", out var p) ? p.ToString() : null))
                .ToList()
            : [];

        var yearMatch = Regex.Match(Str("pubdate"), @"\d{4}");
        return new(pmid, Str("title"), Str("source"), yearMatch.Success ? int.Parse(yearMatch.Value) : null, authorText, doi, pubTypes, links);
    }

    /// <summary>
    /// Reads PubMed's own markers for research that should not be relied on. PubMed adds these when a journal
    /// publishes a notice, so checking regularly catches retractions that happen after a paper was reviewed.
    /// <list type="bullet">
    ///   <item>Publication type "Retracted Publication", or a "Retraction in" link: the paper was retracted.</item>
    ///   <item>Publication type "Retraction Notice" / "Retraction of Publication": the record is the notice itself, not a study.</item>
    ///   <item>An "Expression of concern in" link: the journal has serious doubts but has not (yet) retracted.</item>
    /// </list>
    /// Retraction wins over concern. Returns null when PubMed shows neither.
    /// </summary>
    public static IntegrityFlag? ClassifyIntegrity(IEnumerable<string> publicationTypes, IEnumerable<PubMedLink> links)
    {
        var types = publicationTypes.Select(t => t.Trim().ToLowerInvariant()).ToHashSet();
        var linkList = links.ToList();
        string Pmids(string linkType)
        {
            var ids = linkList.Where(l => l.Type.Equals(linkType, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(l.Pmid))
                .Select(l => l.Pmid!).Distinct().ToList();
            return ids.Count == 0 ? "" : $" (notice PMID {string.Join(", ", ids)})";
        }

        bool HasLink(string linkType) => linkList.Any(l => l.Type.Equals(linkType, StringComparison.OrdinalIgnoreCase));

        if (types.Contains("retracted publication") || HasLink("Retraction in"))
            return new(VerificationStatus.Retracted, $"PubMed marks this paper as retracted{Pmids("Retraction in")}.");
        if (types.Contains("retraction notice") || types.Contains("retraction of publication"))
            return new(VerificationStatus.Retracted, "This PubMed record is a retraction notice, not a study.");
        if (HasLink("Expression of concern in"))
            return new(VerificationStatus.ExpressionOfConcern,
                $"The journal has published an expression of concern about this paper{Pmids("Expression of concern in")}.");
        return null;
    }

    /// <summary>Maps PubMed publication types to <see cref="EvidenceType"/>, strongest design first.</summary>
    public static EvidenceType MapEvidenceType(IEnumerable<string> pubTypes)
    {
        var t = pubTypes.Select(x => x.ToLowerInvariant()).ToHashSet();
        if (t.Contains("meta-analysis")) return EvidenceType.MetaAnalysis;
        if (t.Contains("systematic review")) return EvidenceType.SystematicReview;
        if (t.Contains("practice guideline") || t.Contains("guideline")) return EvidenceType.PositionStand;
        if (t.Contains("consensus development conference")) return EvidenceType.ConsensusStatement;
        if (t.Contains("randomized controlled trial")) return EvidenceType.RandomizedControlledTrial;
        if (t.Contains("review")) return EvidenceType.NarrativeReview;
        return EvidenceType.Other;
    }

    /// <summary>Lower-case letters and digits only, so "Title." and "title" compare equal during verification.</summary>
    public static string NormalizeTitle(string title)
    {
        var sb = new StringBuilder(title.Length);
        foreach (var c in title.ToLowerInvariant())
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    private async Task<JsonDocument> GetJsonAsync(string relative, CancellationToken ct)
    {
        var url = new StringBuilder(_o.BaseUrl.TrimEnd('/') + "/" + relative);
        url.Append("&tool=").Append(Uri.EscapeDataString(_o.Tool));
        if (_o.Email.Length > 0) url.Append("&email=").Append(Uri.EscapeDataString(_o.Email));
        if (_o.ApiKey.Length > 0) url.Append("&api_key=").Append(Uri.EscapeDataString(_o.ApiKey));

        await Gate.WaitAsync(ct);
        try
        {
            var wait = _lastCallUtc.AddMilliseconds(_o.MinDelayMs) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            using var response = await http.GetAsync(url.ToString(), ct);
            _lastCallUtc = DateTime.UtcNow;
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        finally
        {
            Gate.Release();
        }
    }
}
